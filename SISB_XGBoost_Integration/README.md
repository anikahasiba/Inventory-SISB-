# SISB XGBoost Demand Forecast Integration

This folder contains the integration package for the Kaggle-trained SISB demand forecasting model. It preserves the existing layering:

`SISB.Entities → SISB.DataAccess → SISB.Facade → SISB.Web.Service`

## Important model artifact note

The trained model binary `sisb_demand_xgb.joblib` is intentionally not committed in this branch. Copy it from your previously downloaded `sisb_demand_forecasting_artifacts.zip` into:

`SISB.ML/artifacts/sisb_demand_xgb.joblib`

The feature schema, mapping, metadata and validation metrics are included in this repository branch.

## Install after pulling this branch

From the SISB solution root:

```powershell
git pull origin feature/sisb-xgboost-demand-forecast
Set-ExecutionPolicy -Scope Process -ExecutionPolicy Bypass
.\SISB_XGBoost_Integration\install.ps1 -ProjectRoot .
```

Then copy the model binary as noted above.

## Configure mapping

Inspect actual SISB categories:

```sql
SELECT CategoryId, Name, ParentCategoryId
FROM dbo.Categories
ORDER BY CategoryId;
```

Edit `SISB.Web.Service/appsettings.json` and map every SISB CategoryId to a code from `SISB.ML/artifacts/family_mapping.json`. Set KaggleStoreNumber to a deliberate Kaggle store_nbr (1–54); it is not a SISB warehouse ID.

Example format only:

```json
{
  "DemandForecasting": {
    "ApiBaseUrl": "http://127.0.0.1:8000/",
    "KaggleStoreNumber": 1,
    "HistoryDays": 90,
    "CategoryFamilyCodes": {
      "1": 8,
      "2": 3
    }
  }
}
```

Do not use the example CategoryId mappings without checking your database.

## Run the ML service

```powershell
cd SISB.ML
py -3.11 -m venv .venv
.\.venv\Scripts\Activate.ps1
python -m pip install --upgrade pip
pip install -r requirements.txt
python -m uvicorn app.main:app --host 127.0.0.1 --port 8000 --reload
```

Check `http://127.0.0.1:8000/health`.

## Run SISB Web Service

In another terminal at the solution root, configure your existing SQL Server `DefaultConnection` (User Secrets or environment variables), then:

```powershell
dotnet restore
dotnet build SISB.slnx
dotnet run --project SISB.Web.Service
```

Test (replace product ID and port as needed):

```powershell
Invoke-RestMethod -Method Post -Uri 'https://localhost:7277/api/demand-forecast/products/2?days=7' -SkipCertificateCheck
```

## Limitations to understand

- The Kaggle training target is store × product family, not SISB individual SKU demand. This is a transfer prototype, not validated product-level SISB accuracy.
- The current SISB snapshot has CategoryId but no warehouse key in the inspected product/sale schema. KaggleStoreNumber is an explicit model input approximation.
- SISB has no equivalent promotion input in its current product/sale schema; future promotions are sent as zero.
- Missing transaction dates become zero demand. Stockout days can therefore understate latent demand.
- Returns are subtracted on the return date. Evaluate this policy against your business rules.
- ForecastResult has no ForecastDate property, so each daily forecast is stored with Horizon 1–7 and forecast dates are returned in the API response.
- Confidence is a history-coverage heuristic, not a calibrated confidence interval. MAE/MAPE/lower/upper bounds are not populated per SKU.
- Kaggle validation metrics are not proof of SISB accuracy. Backtest on SISB data and consider retraining/fine-tuning before purchase decisions.
- The API is intended for local/private-network testing. Add your application's authentication/authorization before exposing it.

