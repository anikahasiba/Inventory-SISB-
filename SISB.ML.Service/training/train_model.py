from __future__ import annotations

import json
import os
from datetime import datetime, timedelta, timezone
from pathlib import Path

import numpy as np
from dotenv import load_dotenv
from sklearn.metrics import mean_absolute_error, mean_squared_error

from app.database import fetch_daily_sales
from app.features import FEATURE_COLUMNS, build_panels, build_training_frame, make_feature_row
from app.modeling import build_model

load_dotenv()

BASE_DIR = Path(__file__).resolve().parents[1]
DEFAULT_MODEL_PATH = BASE_DIR / "artifacts" / "demand_xgboost.joblib"
DEFAULT_METADATA_PATH = BASE_DIR / "artifacts" / "metadata.json"
MIN_HISTORY_DAYS = 60


def evaluate_seven_day_holdout(model, panels, cutoff_date):
    actual_values: list[float] = []
    predicted_values: list[float] = []
    evaluated_products = 0

    for product_id, series in panels.items():
        cutoff_index = sum(day <= cutoff_date for day in series.dates)
        if cutoff_index < 28 or cutoff_index + 7 > len(series.dates):
            continue

        history = series.quantities[:cutoff_index]
        product_actual: list[float] = []
        product_predicted: list[float] = []

        for offset in range(7):
            target_date = series.dates[cutoff_index + offset]
            features = make_feature_row(product_id, target_date, history)
            frame = __import__("pandas").DataFrame([features], columns=FEATURE_COLUMNS)
            prediction = max(float(model.predict(frame)[0]), 0.0)
            if not np.isfinite(prediction):
                prediction = 0.0

            product_predicted.append(prediction)
            product_actual.append(series.quantities[cutoff_index + offset])
            history.append(prediction)

        actual_values.extend(product_actual)
        predicted_values.extend(product_predicted)
        evaluated_products += 1

    if not actual_values:
        return {
            "mae": None,
            "rmse": None,
            "wape_percent": None,
            "validation_products": 0,
            "validation_days_per_product": 7,
        }

    absolute_error = np.abs(np.asarray(actual_values) - np.asarray(predicted_values))
    actual_total = float(np.sum(actual_values))
    wape = float(np.sum(absolute_error) / actual_total * 100.0) if actual_total > 0 else None

    return {
        "mae": round(float(mean_absolute_error(actual_values, predicted_values)), 4),
        "rmse": round(float(np.sqrt(mean_squared_error(actual_values, predicted_values))), 4),
        "wape_percent": round(wape, 4) if wape is not None else None,
        "validation_products": evaluated_products,
        "validation_days_per_product": 7,
    }


def main() -> None:
    print("Reading daily net sales from SISB SQL Server...")
    rows = fetch_daily_sales()
    if not rows:
        raise SystemExit("No eligible sales were found. Check whether SISB has confirmed sales.")

    as_of_date = datetime.now(timezone.utc).date() - timedelta(days=1)
    all_panels = build_panels(rows, as_of_date=as_of_date)
    panels = {
        product_id: series
        for product_id, series in all_panels.items()
        if len(series.quantities) >= MIN_HISTORY_DAYS
        and sum(quantity > 0 for quantity in series.quantities) >= 3
    }

    if not panels:
        raise SystemExit(
            "No products meet the minimum history rule: 60 calendar days "
            "and sales on at least 3 days."
        )

    training_frame = build_training_frame(panels)
    cutoff_date = as_of_date - timedelta(days=7)
    train_frame = training_frame[training_frame["target_date"] <= cutoff_date]

    if len(train_frame) < 100:
        raise SystemExit(
            f"Only {len(train_frame)} training rows are available. "
            "Add more historical sales or include more products before training."
        )

    print(
        f"Products: {len(panels)} | Training rows: {len(train_frame)} | "
        f"7-day holdout begins: {cutoff_date + timedelta(days=1)}"
    )

    validation_model = build_model()
    validation_model.fit(
        train_frame[FEATURE_COLUMNS],
        train_frame["target"],
    )
    metrics = evaluate_seven_day_holdout(validation_model, panels, cutoff_date)

    print("Validation metrics:")
    print(json.dumps(metrics, indent=2))

    # Evaluate first, then fit the production model with all available observations.
    production_model = build_model()
    production_model.fit(
        training_frame[FEATURE_COLUMNS],
        training_frame["target"],
    )

    model_path = Path(os.getenv("SISB_ML_MODEL_PATH", str(DEFAULT_MODEL_PATH)))
    metadata_path = Path(os.getenv("SISB_ML_METADATA_PATH", str(DEFAULT_METADATA_PATH)))
    if not model_path.is_absolute():
        model_path = BASE_DIR / model_path
    if not metadata_path.is_absolute():
        metadata_path = BASE_DIR / metadata_path

    model_path.parent.mkdir(parents=True, exist_ok=True)
    metadata_path.parent.mkdir(parents=True, exist_ok=True)

    import joblib

    joblib.dump(production_model, model_path)

    metadata = {
        "model_name": "XGBoost global model",
        "trained_at_utc": datetime.now(timezone.utc).isoformat(),
        "history_end_date": as_of_date.isoformat(),
        "history_days_requested": int(os.getenv("SISB_ML_HISTORY_DAYS", "730")),
        "product_count": len(panels),
        "training_row_count": len(training_frame),
        "validation_cutoff_date": cutoff_date.isoformat(),
        "validation_metrics": metrics,
        "feature_columns": FEATURE_COLUMNS,
        "target_definition": (
            "Daily sale quantity minus quantities returned against the original sale item; "
            "draft and voided sales are excluded."
        ),
    }

    with metadata_path.open("w", encoding="utf-8") as file:
        json.dump(metadata, file, indent=2)

    print(f"Saved model: {model_path}")
    print(f"Saved metadata: {metadata_path}")
    print("Training completed. Restart FastAPI if it is already running.")


if __name__ == "__main__":
    main()
