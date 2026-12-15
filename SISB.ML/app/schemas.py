from datetime import date, datetime
from pydantic import BaseModel, ConfigDict, Field, model_validator


class HistoryPoint(BaseModel):
    model_config = ConfigDict(extra="forbid")

    date: date
    sales: float = Field(ge=0, allow_inf_nan=False)


class ForecastRequest(BaseModel):
    model_config = ConfigDict(extra="forbid")

    product_id: int = Field(gt=0)
    # Kaggle feature; this is NOT a SISB warehouse ID.
    store_nbr: int = Field(ge=1, le=54)
    family_code: int = Field(ge=0, le=32)
    forecast_start_date: date
    history: list[HistoryPoint] = Field(min_length=1)
    horizon: int = Field(default=7, ge=1, le=7)
    future_onpromotion: list[int] | None = None

    @model_validator(mode="after")
    def validate_promotions(self):
        if self.future_onpromotion is not None:
            if len(self.future_onpromotion) != self.horizon:
                raise ValueError("future_onpromotion must contain exactly horizon values")
            if any(value < 0 for value in self.future_onpromotion):
                raise ValueError("future_onpromotion values cannot be negative")
        if any(point.date >= self.forecast_start_date for point in self.history):
            raise ValueError("history dates must be earlier than forecast_start_date")
        return self


class ForecastDay(BaseModel):
    horizon: int
    forecast_date: date
    predicted_qty: float


class ForecastResponse(BaseModel):
    product_id: int
    model_name: str
    model_version: str
    generated_at_utc: datetime
    forecast_start_date: date
    forecasts: list[ForecastDay]
