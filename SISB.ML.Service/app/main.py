from __future__ import annotations

import hmac
import json
import logging
import os
from datetime import datetime, timedelta, timezone
from functools import lru_cache
from pathlib import Path
from typing import Any

import joblib
import pyodbc
from dotenv import load_dotenv
from fastapi import Depends, FastAPI, Header, HTTPException
from pydantic import BaseModel, Field

from app.database import fetch_active_product, fetch_daily_sales
from app.features import build_panels
from app.modeling import predict_recursive

load_dotenv()
logging.basicConfig(level=logging.INFO)
logger = logging.getLogger("sisb.ml")

BASE_DIR = Path(__file__).resolve().parents[1]
DEFAULT_MODEL_PATH = BASE_DIR / "artifacts" / "demand_xgboost.joblib"
DEFAULT_METADATA_PATH = BASE_DIR / "artifacts" / "metadata.json"

app = FastAPI(
    title="SISB Demand Forecast API",
    version="1.0.0",
    description="XGBoost daily demand forecasts for the next seven days.",
)


class ForecastRequest(BaseModel):
    horizon_days: int = Field(default=7, ge=7, le=7)


class DailyForecast(BaseModel):
    forecast_date: datetime | str
    predicted_quantity: float


class ForecastResponse(BaseModel):
    product_id: int
    product_name: str
    unit: str
    model_name: str
    horizon_days: int
    generated_at_utc: datetime
    history_start_date: str
    history_end_date: str
    history_days: int
    daily_forecasts: list[DailyForecast]
    total_predicted_quantity: float
    validation_metrics: dict[str, Any] | None = None


def require_api_key(
    x_sisb_ml_key: str | None = Header(default=None, alias="X-SISB-ML-KEY"),
) -> None:
    expected_key = os.getenv("SISB_ML_API_KEY")
    if not expected_key:
        raise HTTPException(
            status_code=503,
            detail="SISB_ML_API_KEY is not configured in the FastAPI environment.",
        )

    if not x_sisb_ml_key or not hmac.compare_digest(expected_key, x_sisb_ml_key):
        raise HTTPException(status_code=401, detail="Invalid ML service credentials.")


@lru_cache(maxsize=2)
def _load_model_cached(model_path: str, modified_ns: int):
    del modified_ns
    return joblib.load(model_path)


def load_model():
    model_path = Path(os.getenv("SISB_ML_MODEL_PATH", str(DEFAULT_MODEL_PATH)))
    if not model_path.is_absolute():
        model_path = BASE_DIR / model_path

    if not model_path.exists():
        raise HTTPException(
            status_code=503,
            detail="The XGBoost model is not trained yet. Run: python -m training.train_model",
        )

    return _load_model_cached(str(model_path), model_path.stat().st_mtime_ns)


def load_validation_metrics() -> dict[str, Any] | None:
    metadata_path = Path(os.getenv("SISB_ML_METADATA_PATH", str(DEFAULT_METADATA_PATH)))
    if not metadata_path.is_absolute():
        metadata_path = BASE_DIR / metadata_path

    if not metadata_path.exists():
        return None

    try:
        with metadata_path.open("r", encoding="utf-8") as file:
            metadata = json.load(file)
        return metadata.get("validation_metrics")
    except (OSError, json.JSONDecodeError):
        logger.exception("Could not read forecast model metadata.")
        return None


@app.get("/health")
def health() -> dict[str, Any]:
    model_path = Path(os.getenv("SISB_ML_MODEL_PATH", str(DEFAULT_MODEL_PATH)))
    if not model_path.is_absolute():
        model_path = BASE_DIR / model_path

    return {
        "status": "healthy",
        "model_trained": model_path.exists(),
        "model_name": "XGBoost",
    }


@app.post(
    "/api/forecast/products/{product_id}",
    response_model=ForecastResponse,
    dependencies=[Depends(require_api_key)],
)
def forecast_product(
    product_id: int,
    request: ForecastRequest,
) -> ForecastResponse:
    try:
        product = fetch_active_product(product_id)
        if product is None:
            raise HTTPException(status_code=404, detail="Active product was not found.")

        rows = fetch_daily_sales(product_id=product_id)
    except HTTPException:
        raise
    except RuntimeError as exc:
        raise HTTPException(status_code=503, detail=str(exc)) from exc
    except pyodbc.Error as exc:
        logger.exception("SQL Server query failed while preparing a demand forecast.")
        raise HTTPException(
            status_code=503,
            detail="Could not read SISB sales history. Check the SQL Server connection and permissions.",
        ) from exc

    as_of_date = datetime.now(timezone.utc).date() - timedelta(days=1)
    panels = build_panels(rows, as_of_date=as_of_date)
    series = panels.get(product_id)

    if series is None:
        raise HTTPException(
            status_code=422,
            detail="This product has no eligible sales history in the configured history window.",
        )

    positive_days = sum(quantity > 0 for quantity in series.quantities)
    if len(series.quantities) < 60 or positive_days < 3:
        raise HTTPException(
            status_code=422,
            detail=(
                "At least 60 calendar days of history and sales on at least 3 days "
                "are required for this first forecasting version."
            ),
        )

    model = load_model()
    forecasts = predict_recursive(
        model=model,
        product_id=product_id,
        last_observed_date=series.dates[-1],
        history=series.quantities,
        horizon_days=request.horizon_days,
    )

    rounded_forecasts = [
        DailyForecast(
            forecast_date=item["forecast_date"].isoformat(),
            predicted_quantity=round(float(item["predicted_quantity"]), 3),
        )
        for item in forecasts
    ]

    return ForecastResponse(
        product_id=product_id,
        product_name=str(product.get("ProductName", series.product_name)),
        unit=str(product.get("Unit", series.unit)),
        model_name="XGBoost global model (recursive daily forecast)",
        horizon_days=request.horizon_days,
        generated_at_utc=datetime.now(timezone.utc),
        history_start_date=series.dates[0].isoformat(),
        history_end_date=series.dates[-1].isoformat(),
        history_days=len(series.quantities),
        daily_forecasts=rounded_forecasts,
        total_predicted_quantity=round(
            sum(item.predicted_quantity for item in rounded_forecasts), 3
        ),
        validation_metrics=load_validation_metrics(),
    )
