from __future__ import annotations

from datetime import date, timedelta

import numpy as np
import pandas as pd
from sklearn.compose import ColumnTransformer
from sklearn.pipeline import Pipeline
from sklearn.preprocessing import OneHotEncoder
from xgboost import XGBRegressor

from app.features import FEATURE_COLUMNS, NUMERIC_FEATURE_COLUMNS, make_feature_row


def build_model() -> Pipeline:
    """Build a global XGBoost model with product ID treated as categorical."""
    preprocess = ColumnTransformer(
        transformers=[
            ("product", OneHotEncoder(handle_unknown="ignore"), ["product_id"]),
            ("numeric", "passthrough", NUMERIC_FEATURE_COLUMNS),
        ],
        remainder="drop",
    )

    estimator = XGBRegressor(
        objective="reg:squarederror",
        eval_metric="mae",
        n_estimators=450,
        learning_rate=0.035,
        max_depth=5,
        min_child_weight=3,
        subsample=0.85,
        colsample_bytree=0.85,
        reg_lambda=5.0,
        tree_method="hist",
        random_state=42,
        n_jobs=-1,
    )

    return Pipeline([("preprocess", preprocess), ("model", estimator)])


def predict_recursive(
    model: Pipeline,
    product_id: int,
    last_observed_date: date,
    history: list[float],
    horizon_days: int = 7,
) -> list[dict[str, float | date]]:
    """Predict day by day and feed each prediction into the next forecast step."""
    working_history = [max(float(value), 0.0) for value in history]
    forecasts: list[dict[str, float | date]] = []

    for offset in range(1, horizon_days + 1):
        forecast_date = last_observed_date + timedelta(days=offset)
        features = make_feature_row(product_id, forecast_date, working_history)
        feature_frame = pd.DataFrame([features], columns=FEATURE_COLUMNS)
        prediction = float(model.predict(feature_frame)[0])

        if not np.isfinite(prediction):
            prediction = 0.0

        prediction = max(prediction, 0.0)
        forecasts.append(
            {
                "forecast_date": forecast_date,
                "predicted_quantity": prediction,
            }
        )
        working_history.append(prediction)

    return forecasts
