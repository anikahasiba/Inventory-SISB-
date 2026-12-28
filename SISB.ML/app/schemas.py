from datetime import date as Date, datetime, timedelta
from pydantic import BaseModel, ConfigDict, Field, model_validator


class HistoryPoint(BaseModel):
    model_config = ConfigDict(extra="forbid", strict=True)

    # Use Date as the type alias so the field named "date" does not shadow
    # the imported type during Pydantic's model construction.
    # Field-level strict=False accepts ISO-8601 date strings from JSON.
    date: Date = Field(strict=False)
    sales: float = Field(ge=0, allow_inf_nan=False)


class ForecastRequest(BaseModel):
    model_config = ConfigDict(extra="forbid", strict=True)

    product_id: int = Field(gt=0)
    # Kaggle feature; this is NOT a SISB warehouse ID.
    store_nbr: int = Field(ge=1, le=54)
    family_code: int = Field(ge=0, le=32)
    # Accept ISO-8601 date strings sent by ASP.NET Core JSON serialization.
    forecast_start_date: Date = Field(strict=False)
    history: list[HistoryPoint] = Field(min_length=28)
    horizon: int = Field(default=7, ge=1, le=7)
    future_onpromotion: list[int] | None = None

    @model_validator(mode="after")
    def validate_history_and_promotions(self):
        dates = [point.date for point in self.history]
        if len(dates) != len(set(dates)):
            raise ValueError("history must not contain duplicate dates")

        if any(day >= self.forecast_start_date for day in dates):
            raise ValueError("history dates must be earlier than forecast_start_date")

        ordered_dates = sorted(dates)
        expected_dates = [
            self.forecast_start_date - timedelta(days=offset)
            for offset in range(len(ordered_dates), 0, -1)
        ]
        if ordered_dates != expected_dates:
            raise ValueError(
                "history must contain consecutive daily records ending on the day "
                "before forecast_start_date; include zero-sales days explicitly"
            )

        if self.future_onpromotion is not None:
            if len(self.future_onpromotion) != self.horizon:
                raise ValueError("future_onpromotion must contain exactly horizon values")
            if any(value < 0 for value in self.future_onpromotion):
                raise ValueError("future_onpromotion values cannot be negative")

        return self


class ForecastDay(BaseModel):
    horizon: int = Field(ge=1, le=7)
    forecast_date: Date
    predicted_qty: float = Field(ge=0, allow_inf_nan=False)


class ForecastResponse(BaseModel):
    product_id: int = Field(gt=0)
    model_name: str
    model_version: str
    generated_at_utc: datetime
    forecast_start_date: Date
    forecasts: list[ForecastDay] = Field(min_length=1)
