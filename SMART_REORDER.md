# Smart Reorder — Setup, Configuration and Operations

Smart Reorder is the forecast-led replenishment workflow in the existing SISB solution. It evaluates active products, creates or updates reorder suggestions, and can convert selected suggestions into **draft** purchase orders for staff review.

For AI Assistant setup, provider configuration and run instructions, see [AI_ASSISTANT.md](AI_ASSISTANT.md).

> **Important:** Smart Reorder does not approve purchase orders, send supplier emails, or increase on-hand stock. A goods receipt is required to record delivered quantities and update stock.

## 1. Solution components

The feature is split across the existing projects; do not create a second copy of the .NET solution.

| Project | Responsibility |
|---|---|
| `SISB.Entities` | Forecast/reorder options, request/response models, forecast records and reorder suggestion entities. |
| `SISB.DataAccess` | Reads active products, sales, returns, stock and incoming purchase-order quantities; persists forecasts and suggestions. |
| `SISB.Facade` | Calls the ML client, calculates reorder points and suggested quantities, and coordinates refreshes. |
| `SISB.Web.Service` | Hosts the demand-forecast integration and the automatic Smart Reorder background worker. |
| `SISB.Web.UI` | Owner/Manager Smart Reorder dashboard, manual refresh, supplier assignment, dismissal and draft-PO creation. |
| `SISB.ML` | FastAPI inference API that loads and serves the trained XGBoost model. |

The Smart Reorder dashboard is available to users with the `Owner` or `Manager` role.

## 2. Prerequisites

Install and verify:

- A supported .NET SDK matching the solution's target framework.
- SQL Server and a configured SISB database.
- Python 3.11 or another Python version supported by the pinned packages in `SISB.ML/requirements.txt`.
- The Python packages in `SISB.ML/requirements.txt`.
- The three model artifacts listed in [Section 3](#3-required-ml-artifacts).

Use the Python interpreter version that can install every pinned dependency in your environment. Do not assume that a newly released Python version is supported just because a minimum package version is listed.

From the repository root, inspect the installed versions:

```powershell
dotnet --info
py --list
```

## 3. Required ML artifacts

The inference service expects these files inside `SISB.ML/artifacts/`:

| File | Purpose |
|---|---|
| `sisb_demand_xgb.ubj` | Native XGBoost model in UBJSON format. |
| `feature_columns.json` | Ordered feature names expected by the model. |
| `model_metadata.json` | Model name and training/runtime metadata, including the XGBoost version when available. |

These files are model inputs, not generated automatically by starting FastAPI. If they are not present, the API health check returns an error and forecasting cannot run.

The current inference code requires the following ordered feature list:

```json
[
  "store_nbr",
  "family_code",
  "onpromotion",
  "year",
  "month",
  "day",
  "dayofweek",
  "dayofyear",
  "weekofyear",
  "is_weekend",
  "lag_1",
  "lag_7",
  "lag_14",
  "lag_28",
  "rolling_mean_7",
  "rolling_mean_14",
  "rolling_mean_28"
]
```

The model must be trained with the same feature definitions and target transformation expected by `SISB.ML/app/predictor.py`. The current inference implementation transforms the model's log-space prediction back with `expm1`, clamps negative demand to zero, and recursively feeds each forecast day into the next day.

### Exporting a trained XGBoost model

If the trained estimator is an `XGBRegressor` named `model`, export its native Booster as UBJSON:

```python
model.get_booster().save_model("sisb_demand_xgb.ubj")
```

Copy that file into `SISB.ML/artifacts/`. Also export the matching `feature_columns.json` and `model_metadata.json` from the training pipeline. Do not rename a Python `.joblib` or `.pkl` snapshot to `.ubj`; the file must be a genuine XGBoost model saved through XGBoost's `save_model()` API.

Keep the model artifact, feature list, metadata and `requirements.txt` compatible. The inference service logs a warning if the XGBoost version recorded in the metadata differs from the installed runtime version. Prefer pinning the exact training/runtime version after verifying it against the artifact.

## 4. Python ML service setup

In PowerShell, from the repository root:

```powershell
cd SISB.ML

# Use a Python interpreter supported by all packages in requirements.txt.
py -3.11 -m venv .venv
.\.venv\Scripts\Activate.ps1

python --version
python -m pip install --upgrade pip
python -m pip install -r requirements.txt
```

Start the ML API:

```powershell
python -m uvicorn app.main:app --host 127.0.0.1 --port 8000
```

Check the service in another terminal:

```powershell
Invoke-RestMethod http://127.0.0.1:8000/health
```

A healthy response includes `"status": "ready"`, model details, feature count and `"model_format": "ubjson"`. If the health endpoint returns HTTP 503, verify all three artifacts exist and that the model can load with the installed XGBoost version.

The API endpoint used by the .NET client is:

`POST /api/v1/forecast`

It accepts a product identifier, Kaggle store number, Kaggle family code, forecast start date, daily history and a horizon of 1–7 days. The API requires at least 28 calendar days of history ending on the day immediately before the forecast start date.

## 5. .NET configuration

The `DemandForecasting` section must be configured consistently in both:

- `SISB.Web.UI/appsettings.json`
- `SISB.Web.Service/appsettings.json`

Example for local development:

```json
{
  "DemandForecasting": {
    "ApiBaseUrl": "http://127.0.0.1:8000/",
    "KaggleStoreNumber": 1,
    "HistoryDays": 90,
    "CategoryFamilyCodes": {
      "1": 3,
      "2": 8,
      "3": 12
    },
    "DefaultLeadTimeDays": 7,
    "SafetyStockDays": 2,
    "RefreshIntervalHours": 6
  }
}
```

Configuration meanings:

| Setting | Meaning |
|---|---|
| `ApiBaseUrl` | Base URL of the FastAPI service. Keep the trailing slash. |
| `KaggleStoreNumber` | Kaggle Favorita store feature, from 1 to 54. This is **not** a SISB warehouse ID. |
| `HistoryDays` | Number of historical calendar days loaded from SISB sales; the application requires at least 28. |
| `CategoryFamilyCodes` | Maps SISB `CategoryId` values to Kaggle family codes (0–32). |
| `DefaultLeadTimeDays` | Fallback supplier lead time when the selected/preferred supplier has no positive lead time. |
| `SafetyStockDays` | Additional days of average forecast demand held as safety stock. |
| `RefreshIntervalHours` | Worker interval in hours, clamped by the service to 1–24 hours. |

### Category mapping

The example mapping in the repository is a development mapping, not an automatically discovered mapping:

- SISB CategoryId `1` → Kaggle family code `3` (Beverages).
- SISB CategoryId `2` → Kaggle family code `8` (Dairy).
- SISB CategoryId `3` → Kaggle family code `12` (Grocery I).

Verify the actual SISB category names and sales composition before using these mappings for operational purchasing. For each new SISB category, add a semantically appropriate Kaggle family code. The permitted Kaggle family code range is 0–32.

The Kaggle store number and family code are model features used to query a public benchmark-trained model. They do not represent SISB branches, warehouses or category primary keys.

## 6. Start the applications

Keep the Python API running. Open separate PowerShell terminals from the repository root.

Terminal 1 — ML API:

```powershell
cd SISB.ML
.\.venv\Scripts\Activate.ps1
python -m uvicorn app.main:app --host 127.0.0.1 --port 8000
```

Terminal 2 — .NET background service:

```powershell
dotnet run --project .\SISB.Web.Service\SISB.Web.Service.csproj
```

Terminal 3 — Web UI:

```powershell
dotnet run --project .\SISB.Web.UI\SISB.Web.UI.csproj
```

Open the SISB Web UI and navigate to **Smart Reorder** as an Owner or Manager.

The automatic worker is hosted by `SISB.Web.Service`. Starting only `SISB.Web.UI` does not start that worker. The dashboard also provides a manual **Refresh AI suggestions** action.

## 7. How the forecasting and reorder calculation work

### 7.1 Historical demand

For an active product, SISB:

1. Resolves the product's SISB category to a Kaggle family code.
2. Finds all configured SISB categories mapped to the same family code.
3. Aggregates sale quantities for that mapped family by calendar day, excluding draft and voided sales.
4. Subtracts recorded sale returns, with net daily quantities floored at zero.
5. Builds a continuous daily history, filling dates with no sales as zero.
6. Calculates the product's recent share of mapped-family sales.

The model predicts store/family demand, not SKU-level demand. SISB multiplies each family-level daily prediction by the product's historical sales share to obtain a product-level forecast estimate.

### 7.2 Forecast horizon and confidence

The Smart Reorder workflow requests seven forecast days. The ML API accepts horizons from 1 to 7 days and requires at least 28 calendar days of contiguous history. The .NET facade derives a confidence label from the number of days with observed positive product sales:

- High: at least 60 observed sales days.
- Medium: at least 28 observed sales days.
- Low: fewer than 28 observed sales days.

The current history loader requires at least 28 calendar days of family history before forecasting. Sparse SKU history can still result in low confidence or a zero product sales share.

### 7.3 Reorder point and suggested quantity

For each active product, the Smart Reorder facade calculates:

- Average daily demand = next-seven-day forecast total ÷ 7.
- Lead-time demand = forecast demand during the supplier lead time. The model provides seven days; for lead times longer than seven days, SISB extends the estimate using average daily demand.
- Safety stock = average daily demand × configured `SafetyStockDays`.
- Reorder point = lead-time demand + safety stock.
- Inventory position = current on-hand stock + unreceived quantities in eligible incoming purchase orders.
- Days of stock left = current on-hand stock ÷ average daily demand.
- Suggested quantity = ceiling of lead-time demand + the next seven-day demand + safety stock − inventory position.

A suggestion is created/updated when inventory position is at or below the reorder point and the calculated suggested quantity is positive. An existing open auto-generated suggestion is updated rather than duplicated. When demand is zero or inventory position rises above the reorder point, the open auto-generated suggestion is removed.

### 7.4 Incoming purchase orders and stock

The repository treats unreceived quantities in **Draft**, **Approved** and **PartiallyReceived** purchase orders as planned inbound quantity. Counting drafts helps avoid repeated draft order proposals while a previous suggestion is awaiting review.

Creating a draft purchase order does not change product stock. Approval does not change product stock. Record the actual delivery through **Receive Goods (GRN)** to update stock.

## 8. Working with the Smart Reorder dashboard

1. Open **Smart Reorder**.
2. Review the open suggestions, days of stock left, next-seven-day forecast, reorder point, suggested quantity, supplier, estimated cost and confidence.
3. Use **Refresh AI suggestions** to run a manual evaluation. The Service worker also runs on its configured interval.
4. Assign an active supplier to any suggestion that does not already have one.
5. Select one or more open suggestions with suppliers assigned.
6. Choose **Create draft purchase orders**. Suggestions are grouped into draft purchase orders by supplier.
7. Open each draft in **Purchases**. Review the supplier, expected date, quantities and unit costs; edit the draft where needed.
8. Explicitly approve the purchase order when it is ready.
9. Record delivered quantities through **Receive Goods (GRN)**.

### Dismissal

An Owner or Manager can dismiss an open suggestion. The repository suppresses regeneration of that product's dismissed auto-generated suggestion for 24 hours from the dismissal time. A later automatic/manual evaluation may create a new suggestion after the suppression window if the reorder conditions still apply.

### Supplier assignment

A supplier assigned on an open Smart Reorder suggestion is retained during subsequent auto-refreshes, even when the product itself has no preferred supplier. The selected supplier must remain active. If no active supplier is assigned, the suggestion cannot be converted to a draft purchase order.

## 9. Automatic worker behavior

The `SmartReorderBackgroundService` runs inside `SISB.Web.Service`:

- It evaluates products when the service starts.
- After a normal cycle, it waits the configured refresh interval, clamped to 1–24 hours.
- If no products were evaluated and the result has skips/warnings, or an unexpected exception occurs, it retries after 15 minutes.
- It logs evaluated, updated, removed and skipped counts, plus any warnings.
- The facade serializes refresh operations within the process so the background worker and manual refresh do not concurrently perform the same refresh.

For multiple deployed Service instances, this in-process gate is not a distributed lock. Run one active worker instance unless a distributed coordination mechanism is introduced.

## 10. Troubleshooting

| Symptom | What to check |
|---|---|
| FastAPI health returns HTTP 503 | Confirm `sisb_demand_xgb.ubj`, `feature_columns.json` and `model_metadata.json` exist in `SISB.ML/artifacts/`; inspect the API console for the missing/invalid artifact. |
| Smart Reorder says the ML service is unavailable | Start FastAPI; verify `ApiBaseUrl` in both .NET projects; test `/health`; confirm the API port is reachable from the Service host. |
| A category is skipped | Add the SISB `CategoryId` to `CategoryFamilyCodes` with a valid Kaggle family code (0–32), then restart/retry the evaluation. |
| Configuration says the store number is invalid | Set `KaggleStoreNumber` to an integer from 1 to 54. It is a Kaggle feature, not a SISB warehouse ID. |
| Forecast history is insufficient | Increase `HistoryDays` (minimum 28) and ensure the mapped family has at least 28 calendar days of history ending immediately before the forecast date. |
| No suggestion appears | Check product active status, category mapping, model health, recent net sales, current stock, eligible inbound purchase orders and the configured safety stock/lead time. A zero forecast or inventory position above reorder point does not create an open suggestion. |
| Draft creation is blocked | Assign an active supplier to every selected suggestion and verify the suggestions are still open. |
| Forecast confidence is Low | Check the product's observed positive-sales days. A family forecast is allocated by SKU sales share, so products with little/no recent sales need manual review. |

## 11. Known limitations and operational cautions

- **Benchmark transfer:** The current model is trained on Kaggle Favorita data, not on SISB-specific historical business data.
- **Family-level target:** The trained target is store-by-family demand. Product-level output is an allocation based on recent SKU share; it is not a separately trained SKU forecast.
- **Historical period:** Kaggle Favorita data ends in 2017. Forecasting modern dates is an out-of-training-period extrapolation and should not be treated as validated business accuracy without backtesting.
- **Promotion inputs:** SISB currently supplies zero future promotion values because it does not provide a future promotion plan to the ML request.
- **New/low-sales products:** Products without sufficient observed sales can have low confidence or zero allocated demand. Review these manually.
- **Stock granularity:** The current SISB product stock field is product-level, not warehouse-specific. The Smart Reorder calculation is not a multi-warehouse replenishment optimizer.
- **Mapping quality:** Incorrect SISB category-to-Kaggle-family or store mappings can produce misleading forecasts.
- **Human approval:** Suggestions and draft purchase orders are decision support. Review supplier, quantity, unit cost, cash flow and delivery timing before approving a purchase order.

## 12. Validation checklist

Before using the feature operationally, verify:

- [ ] FastAPI `/health` reports `status: ready`.
- [ ] The three model artifacts match the training feature schema and XGBoost runtime.
- [ ] The same `DemandForecasting` configuration exists in both .NET projects.
- [ ] Every active SISB category has a verified Kaggle family mapping.
- [ ] `KaggleStoreNumber` is a deliberate model-input choice, not copied from a SISB warehouse ID.
- [ ] The Service starts and logs a successful automatic evaluation.
- [ ] Manual refresh completes from the Smart Reorder dashboard.
- [ ] Assigned suppliers are active and selected suggestions can create draft purchase orders.
- [ ] Draft creation and approval do not increase on-hand stock.
- [ ] Goods Receipt updates stock from actually received quantities.
- [ ] Forecast quality has been backtested on SISB data before relying on the suggested quantities for purchasing.
