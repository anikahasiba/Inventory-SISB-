from datetime import date, timedelta

import numpy as np
from app.predictor import DemandPredictor


class FakeModel:
    def num_features(self):
        return 17

    def predict(self, matrix, validate_features=True):
        assert matrix.num_col() == 17
        assert validate_features is False
        return np.array([np.log1p(4.0)], dtype=np.float32)


def test_recursive_forecast_feature_builder_without_loading_artifact():
    predictor = object.__new__(DemandPredictor)
    predictor.features = [
        "store_nbr", "family_code", "onpromotion", "year", "month", "day",
        "dayofweek", "dayofyear", "weekofyear", "is_weekend", "lag_1", "lag_7",
        "lag_14", "lag_28", "rolling_mean_7", "rolling_mean_14", "rolling_mean_28",
    ]
    predictor.model = FakeModel()
    predictor.model_name = "test-model"
    predictor.model_version = "test"

    start = date(2026, 12, 15)
    history = [(start - timedelta(days=offset), 2.0) for offset in range(90, 0, -1)]
    result = predictor.forecast(
        product_id=1, store_nbr=1, family_code=8,
        forecast_start_date=start, history_points=history, horizon=7,
    )
    assert len(result["forecasts"]) == 7
    assert result["forecasts"][0]["predicted_qty"] == 4.0
    assert result["forecasts"][-1]["horizon"] == 7
