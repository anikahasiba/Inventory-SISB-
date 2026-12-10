from __future__ import annotations

from dataclasses import dataclass
from datetime import date, datetime, timedelta
from typing import Any, Iterable

import numpy as np
import pandas as pd

LOOKBACK_DAYS = 28

FEATURE_COLUMNS = [
    "product_id",
    "day_of_week",
    "day_of_month",
    "month",
    "day_of_year",
    "is_weekend",
    "time_index",
    "lag_1",
    "lag_7",
    "lag_14",
    "lag_28",
    "rolling_mean_7",
    "rolling_std_7",
    "rolling_mean_28",
    "rolling_std_28",
    "rolling_sum_7",
    "rolling_sum_28",
]

NUMERIC_FEATURE_COLUMNS = [name for name in FEATURE_COLUMNS if name != "product_id"]


@dataclass(frozen=True)
class ProductSeries:
    product_id: int
    product_name: str
    unit: str
    dates: list[date]
    quantities: list[float]


def _to_date(value: Any) -> date:
    if isinstance(value, datetime):
        return value.date()
    if isinstance(value, date):
        return value
    return pd.Timestamp(value).date()


def build_panels(
    rows: Iterable[dict[str, Any]],
    as_of_date: date,
) -> dict[int, ProductSeries]:
    """Create one continuous daily series per product, inserting zero-sale days."""
    grouped: dict[int, dict[str, Any]] = {}

    for row in rows:
        sale_date = _to_date(row["SaleDate"])
        if sale_date > as_of_date:
            continue

        product_id = int(row["ProductId"])
        item = grouped.setdefault(
            product_id,
            {
                "name": str(row["ProductName"]),
                "unit": str(row["Unit"]),
                "daily": {},
            },
        )
        day_quantity = float(row["NetQuantity"] or 0)
        item["daily"][sale_date] = item["daily"].get(sale_date, 0.0) + max(day_quantity, 0.0)

    panels: dict[int, ProductSeries] = {}
    for product_id, item in grouped.items():
        if not item["daily"]:
            continue

        start_date = min(item["daily"])
        if start_date > as_of_date:
            continue

        days = (as_of_date - start_date).days + 1
        dates = [start_date + timedelta(days=offset) for offset in range(days)]
        quantities = [float(item["daily"].get(day, 0.0)) for day in dates]

        panels[product_id] = ProductSeries(
            product_id=product_id,
            product_name=item["name"],
            unit=item["unit"],
            dates=dates,
            quantities=quantities,
        )

    return panels


def make_feature_row(
    product_id: int,
    target_date: date,
    history: list[float],
) -> dict[str, Any]:
    """Build features using observations strictly before target_date."""
    if len(history) < LOOKBACK_DAYS:
        raise ValueError(f"At least {LOOKBACK_DAYS} prior days are required.")

    values = np.asarray(history, dtype=float)
    last_7 = values[-7:]
    last_28 = values[-28:]

    return {
        "product_id": str(product_id),
        "day_of_week": target_date.weekday(),
        "day_of_month": target_date.day,
        "month": target_date.month,
        "day_of_year": target_date.timetuple().tm_yday,
        "is_weekend": int(target_date.weekday() >= 5),
        "time_index": len(history),
        "lag_1": float(values[-1]),
        "lag_7": float(values[-7]),
        "lag_14": float(values[-14]),
        "lag_28": float(values[-28]),
        "rolling_mean_7": float(np.mean(last_7)),
        "rolling_std_7": float(np.std(last_7)),
        "rolling_mean_28": float(np.mean(last_28)),
        "rolling_std_28": float(np.std(last_28)),
        "rolling_sum_7": float(np.sum(last_7)),
        "rolling_sum_28": float(np.sum(last_28)),
    }


def build_training_frame(panels: dict[int, ProductSeries]) -> pd.DataFrame:
    """Create supervised rows. Each target uses only prior days as features."""
    records: list[dict[str, Any]] = []

    for product_id, series in panels.items():
        for index in range(LOOKBACK_DAYS, len(series.dates)):
            row = make_feature_row(
                product_id,
                series.dates[index],
                series.quantities[:index],
            )
            row["target_date"] = series.dates[index]
            row["target"] = float(series.quantities[index])
            records.append(row)

    if not records:
        return pd.DataFrame(columns=FEATURE_COLUMNS + ["target_date", "target"])

    return pd.DataFrame.from_records(records)
