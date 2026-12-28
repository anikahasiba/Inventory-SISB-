from __future__ import annotations

import json
import math
import os
import warnings
from datetime import date, datetime, timedelta, timezone
from pathlib import Path

import numpy as np
import pandas as pd
import xgboost


class DemandPredictor:
    """Loads a portable native XGBoost UBJSON model and performs recursive forecasts."""

    def __init__(self, artifact_dir: str | Path | None = None):
        default_dir = Path(__file__).resolve().parents[1] / "artifacts"
        self.artifact_dir = Path(artifact_dir or os.getenv("SISB_MODEL_DIR", default_dir))
        model_path = self.artifact_dir / "sisb_demand_xgb.ubj"
        features_path = self.artifact_dir / "feature_columns.json"
        metadata_path = self.artifact_dir / "model_metadata.json"

        for path in (model_path, features_path, metadata_path):
            if not path.is_file():
                raise FileNotFoundError(f"Required model artifact not found: {path}")

        self.features: list[str] = json.loads(features_path.read_text(encoding="utf-8"))
        self.metadata = json.loads(metadata_path.read_text(encoding="utf-8"))
        expected = [
            "store_nbr", "family_code", "onpromotion", "year", "month", "day",
            "dayofweek", "dayofyear", "weekofyear", "is_weekend", "lag_1", "lag_7",
            "lag_14", "lag_28", "rolling_mean_7", "rolling_mean_14", "rolling_mean_28",
        ]
        if self.features != expected:
            raise ValueError("feature_columns.json does not match the supported inference schema.")

        expected_version = str(self.metadata.get("xgboost_version", ""))
        if expected_version and expected_version != xgboost.__version__:
            warnings.warn(
                f"Artifact metadata records training XGBoost {expected_version}, "
                f"while runtime is {xgboost.__version__}. "
                "Use the exact runtime version recorded in model_metadata.json and pinned in requirements.txt.",
                RuntimeWarning,
            )

        self.model = xgboost.Booster()
        self.model.load_model(model_path)
        if self.model.num_features() != len(self.features):
            raise ValueError(
                f"Model has {self.model.num_features()} features, "
                f"but feature_columns.json defines {len(self.features)}."
            )

        self.model_name = self.metadata.get("model_name", "SISB XGBoost Demand Forecast")
        self.model_version = expected_version or xgboost.__version__

    def health(self) -> dict:
        return {
            "status": "ready",
            "model_name": self.model_name,
            "model_version": self.model_version,
            "xgboost_runtime_version": xgboost.__version__,
            "feature_count": len(self.features),
            "model_format": "ubjson",
        }

    def forecast(
        self,
        *,
        product_id: int,
        store_nbr: int,
        family_code: int,
        forecast_start_date: date,
        history_points: list[tuple[date, float]],
        horizon: int,
        future_onpromotion: list[int] | None = None,
    ) -> dict:
        if product_id <= 0:
            raise ValueError("product_id must be positive")
        if not 1 <= store_nbr <= 54:
            raise ValueError("store_nbr must be between 1 and 54")
        if not 0 <= family_code <= 32:
            raise ValueError("family_code must be between 0 and 32")
        if not 1 <= horizon <= 7:
            raise ValueError("horizon must be between 1 and 7")
        if not history_points:
            raise ValueError("At least one historical daily sales point is required")

        grouped: dict[date, float] = {}
        for day, sales in history_points:
            value = float(sales)
            if day >= forecast_start_date:
                raise ValueError("History must end before forecast_start_date")
            if not math.isfinite(value) or value < 0:
                raise ValueError("Historical sales must be finite and non-negative")
            if day in grouped:
                raise ValueError(f"Duplicate historical date: {day.isoformat()}")
            grouped[day] = value

        first_day = min(grouped)
        last_day = max(grouped)
        if last_day != forecast_start_date - timedelta(days=1):
            raise ValueError("History must include the day immediately before forecast_start_date")

        dates = pd.date_range(first_day, last_day, freq="D")
        if len(dates) != len(grouped):
            raise ValueError(
                "History must contain consecutive daily records; include zero-sales days explicitly"
            )
        if len(dates) < 28:
            raise ValueError(f"At least 28 calendar days of history are required; got {len(dates)}")

        history = [grouped[ts.date()] for ts in dates]
        promotions = future_onpromotion if future_onpromotion is not None else [0] * horizon
        if len(promotions) != horizon:
            raise ValueError("future_onpromotion must contain one value per forecast day")
        if any(not isinstance(value, int) or isinstance(value, bool) or value < 0 for value in promotions):
            raise ValueError("future_onpromotion values must be non-negative integers")

        forecasts = []
        for step in range(horizon):
            forecast_date = forecast_start_date + timedelta(days=step)
            dt = pd.Timestamp(forecast_date)
            row = {
                "store_nbr": store_nbr,
                "family_code": family_code,
                "onpromotion": promotions[step],
                "year": int(dt.year),
                "month": int(dt.month),
                "day": int(dt.day),
                "dayofweek": int(dt.dayofweek),
                "dayofyear": int(dt.dayofyear),
                "weekofyear": int(dt.isocalendar().week),
                "is_weekend": int(dt.dayofweek >= 5),
                "lag_1": float(history[-1]),
                "lag_7": float(history[-7]),
                "lag_14": float(history[-14]),
                "lag_28": float(history[-28]),
                "rolling_mean_7": float(np.mean(history[-7:])),
                "rolling_mean_14": float(np.mean(history[-14:])),
                "rolling_mean_28": float(np.mean(history[-28:])),
            }
            feature_values = np.asarray(
                [[row[name] for name in self.features]],
                dtype=np.float32,
            )
            matrix = xgboost.DMatrix(feature_values)
            log_prediction = float(
                self.model.predict(matrix, validate_features=False)[0]
            )
            if not math.isfinite(log_prediction):
                raise ValueError(f"Non-finite model output for {forecast_date}")
            prediction = max(0.0, float(np.expm1(log_prediction)))
            if not math.isfinite(prediction):
                raise ValueError(f"Non-finite model prediction for {forecast_date}")

            forecasts.append({
                "horizon": step + 1,
                "forecast_date": forecast_date.isoformat(),
                "predicted_qty": round(prediction, 3),
            })
            history.append(prediction)

        return {
            "product_id": product_id,
            "model_name": self.model_name,
            "model_version": self.model_version,
            "generated_at_utc": datetime.now(timezone.utc).isoformat(),
            "forecast_start_date": forecast_start_date.isoformat(),
            "forecasts": forecasts,
        }
