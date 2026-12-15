from functools import lru_cache

from fastapi import FastAPI, HTTPException

from .predictor import DemandPredictor
from .schemas import ForecastRequest, ForecastResponse

app = FastAPI(
    title="SISB Demand Forecasting API",
    version="1.0.0",
    description="Serves the Kaggle-trained XGBoost model.",
)


@lru_cache(maxsize=1)
def get_predictor() -> DemandPredictor:
    return DemandPredictor()


@app.get("/health")
def health():
    try:
        return get_predictor().health()
    except Exception as exc:
        raise HTTPException(status_code=503, detail=f"Model unavailable: {exc}") from exc


@app.post("/api/v1/forecast", response_model=ForecastResponse)
def create_forecast(request: ForecastRequest):
    try:
        return get_predictor().forecast(
            product_id=request.product_id,
            store_nbr=request.store_nbr,
            family_code=request.family_code,
            forecast_start_date=request.forecast_start_date,
            history_points=[(point.date, point.sales) for point in request.history],
            horizon=request.horizon,
            future_onpromotion=request.future_onpromotion,
        )
    except (ValueError, FileNotFoundError) as exc:
        raise HTTPException(status_code=422, detail=str(exc)) from exc
    except Exception as exc:
        raise HTTPException(status_code=500, detail=f"Forecast generation failed: {exc}") from exc
