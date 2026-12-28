from datetime import date, timedelta

import numpy as np
import pytest
from pydantic import ValidationError

from app.predictor import DemandPredictor
from app.schemas import ForecastRequest


class FakeModel:
    def num_features(self):
        return 17

    def predict(self, matrix, validate_features=True):
        assert matrix.num_col() == 17
        assert validate_features is False
        return np.array([np.log1p(4.0)], dtype=np.float32)


def build_predictor():
    predictor = object.__new__(DemandPredictor)
    predictor.features = [
        "store_nbr", "family_code", "onpromotion", "year", "month", "day",
        "dayofweek", "dayofyear", "weekofyear", "is_weekend", "lag_1", "lag_7",
        "lag_14", "lag_28", "rolling_mean_7", "rolling_mean_14", "rolling_mean_28",
    ]
    predictor.model = FakeModel()
    predictor.model_name = "test-model"
    predictor.model_version = "test"
    return predictor


def build_history(start: date, days: int = 90):
    return [(start - timedelta(days=offset), 2.0) for offset in range(days, 0, -1)]


def test_recursive_forecast_feature_builder_without_loading_artifact():
    start = date(2026, 12, 15)
    result = build_predictor().forecast(
        product_id=1, store_nbr=1, family_code=8,
        forecast_start_date=start, history_points=build_history(start), horizon=7,
    )
    assert len(result["forecasts"]) == 7
    assert result["forecasts"][0]["predicted_qty"] == 4.0
    assert result["forecasts"][-1]["horizon"] == 7


def test_predictor_rejects_duplicate_history_dates():
    start = date(2026, 12, 15)
    history = build_history(start)
    history[-1] = history[-2]
    with pytest.raises(ValueError, match="Duplicate"):
        build_predictor().forecast(
            product_id=1, store_nbr=1, family_code=8,
            forecast_start_date=start, history_points=history, horizon=7,
        )


def test_predictor_rejects_gaps_in_history():
    start = date(2026, 12, 15)
    history = build_history(start)
    history.pop(10)
    with pytest.raises(ValueError, match="consecutive"):
        build_predictor().forecast(
            product_id=1, store_nbr=1, family_code=8,
            forecast_start_date=start, history_points=history, horizon=7,
        )


def test_request_accepts_iso_date_strings_from_dotnet_json():
    start = date(2026, 12, 15)
    history = [
        {"date": day.isoformat(), "sales": sales}
        for day, sales in build_history(start, 28)
    ]
    request = ForecastRequest(
        product_id=1,
        store_nbr=1,
        family_code=8,
        forecast_start_date=start.isoformat(),
        history=history,
        horizon=7,
    )
    assert request.forecast_start_date == start
    assert request.history[0].date == start - timedelta(days=28)
    assert request.history[-1].date == start - timedelta(days=1)


def test_request_rejects_invalid_date_strings():
    history = [{"date": "not-a-date", "sales": 1.0}]
    with pytest.raises(ValidationError):
        ForecastRequest(
            product_id=1,
            store_nbr=1,
            family_code=8,
            forecast_start_date="2026-12-15",
            history=history * 28,
            horizon=7,
        )


def test_request_rejects_duplicate_dates_and_non_consecutive_history():
    start = date(2026, 12, 15)
    history = [
        {"date": day.isoformat(), "sales": sales}
        for day, sales in build_history(start, 28)
    ]
    with pytest.raises(ValidationError, match="duplicate"):
        ForecastRequest(
            product_id=1, store_nbr=1, family_code=8, forecast_start_date=start.isoformat(),
            history=history + [history[-1]], horizon=7,
        )

    # Keep the required 28 records, but introduce a unique date gap.
    # This ensures the consecutive-date validator runs instead of min_length.
    non_consecutive_history = [point.copy() for point in history]
    non_consecutive_history[0]["date"] = (start - timedelta(days=29)).isoformat()

    with pytest.raises(ValidationError, match="consecutive"):
        ForecastRequest(
            product_id=1, store_nbr=1, family_code=8, forecast_start_date=start.isoformat(),
            history=non_consecutive_history, horizon=7,
        )


def test_request_rejects_invalid_store_family_and_promotion_count():
    start = date(2026, 12, 15)
    history = [
        {"date": day.isoformat(), "sales": sales}
        for day, sales in build_history(start, 28)
    ]
    with pytest.raises(ValidationError):
        ForecastRequest(
            product_id=1, store_nbr=0, family_code=8,
            forecast_start_date=start.isoformat(), history=history,
        )
    with pytest.raises(ValidationError):
        ForecastRequest(
            product_id=1, store_nbr=1, family_code=8,
            forecast_start_date=start.isoformat(), history=history, future_onpromotion=[0],
        )
