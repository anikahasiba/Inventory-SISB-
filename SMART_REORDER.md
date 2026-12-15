# Smart Reorder

The feature is integrated into the existing SISB projects. There is no separate copy of the .NET solution inside this repository.

## Runtime responsibilities

- `SISB.DataAccess` reads sales, returns, product, supplier, stock and incoming purchase-order data, and persists forecasts and reorder suggestions.
- `SISB.Facade` calls the forecasting API and performs reorder calculations.
- `SISB.Web.Service` hosts the automatic background worker and demand-forecast endpoint.
- `SISB.Web.UI` displays suggestions and lets an Owner or Manager assign suppliers, dismiss suggestions, and create draft purchase orders.
- `SISB.ML` is the FastAPI/XGBoost inference service.

## Required model artifact

The trained binary `SISB.ML/artifacts/sisb_demand_xgb.ubj` is not stored in Git. Export the native XGBoost Booster in UBJSON format from the Kaggle training environment and copy it into that exact location. Do not rename the old `.joblib` file; it must be re-exported using XGBoost's `save_model()`.

Example Kaggle export, assuming the trained XGBRegressor is named `model`:

```python
model.get_booster().save_model("/kaggle/working/sisb_demand_xgb.ubj")
```

Download `sisb_demand_xgb.ubj` from Kaggle and place it in `SISB.ML/artifacts/`. The API uses `xgboost.Booster.load_model()` to read the portable model format rather than unpickling a Python estimator snapshot. XGBoost documents JSON/UBJSON as the portable model IO formats; Python pickle is a memory snapshot and is not a portable model interchange format.

## Python setup

Python 3.15.2 is supported by the current ML dependency set. Use the installed Python 3.15 interpreter:

```powershell
cd SISB.ML
py -3.15 -m venv .venv315
.\.venv315\Scripts\Activate.ps1
python --version
python -m pip install --upgrade pip
pip install -r requirements.txt
python -m uvicorn app.main:app --reload --port 8000
```

The Pandas dependency is set to `pandas>=3.0.6,<4.0`, because Pandas 3.0.6 is the first release with Python 3.15 support. Check `http://127.0.0.1:8000/health`; the API should report model status `ready`.

## Configuration

Set `DemandForecasting` in both `SISB.Web.UI/appsettings.json` and `SISB.Web.Service/appsettings.json`:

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

The current local test config uses Kaggle store number `1` and the verified development mappings Beverages (SISB CategoryId 1 → family 3), Dairy (2 → 8), and Grocery I (3 → 12). Kaggle store number 1 is a temporary model input, not a SISB warehouse ID; choose a representative Kaggle store before treating outputs as business forecasts. For new categories, map actual SISB CategoryId values to semantically equivalent Kaggle family codes (0–32). The mapping reference is in `SISB.ML/artifacts/family_mapping.json`.

## Gemini inventory assistant

The AI Assistant uses the existing `SISB.Web.Service` process and database context. It does not replace or disable the Smart Reorder worker.

Request flow:

1. An authenticated Owner or Manager opens the Assistant page in `SISB.Web.UI`.
2. The UI sends the question to its MVC `AssistantController`.
3. A server-side typed HttpClient calls `SISB.Web.Service/api/assistant/ask` using a private shared key. The key is not sent to browser JavaScript.
4. The Service builds a read-only inventory snapshot and calls the Gemini REST API.
5. The answer is returned to the UI and the question/answer are saved to `AiChatLogs` for the current user.

Customer names/contact details, user identities, passwords, authentication tokens, permissions, audit logs and AI chat logs are excluded from the Gemini snapshot. Customer-level values are represented only by aggregates. The assistant cannot create purchase orders, change stock or update business records.

### Configure User Secrets

The Service and UI projects have separate User Secrets IDs. Do not put any of these values in `appsettings.json` or commit them to Git.

From the repository root, generate one private internal service key in PowerShell and store the same value in both projects:

```powershell
$internalKey = [Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(32))

dotnet user-secrets set "AssistantApi:InternalApiKey" $internalKey --project .\SISB.Web.Service\SISB.Web.Service.csproj
dotnet user-secrets set "AssistantApi:InternalApiKey" $internalKey --project .\SISB.Web.UI\SISB.Web.UI.csproj
```

Set your Gemini API key and model only in the Service project:

```powershell
dotnet user-secrets set "Gemini:ApiKey" "YOUR_GEMINI_API_KEY" --project .\SISB.Web.Service\SISB.Web.Service.csproj
dotnet user-secrets set "Gemini:Model" "gemini-3.5-flash-lite" --project .\SISB.Web.Service\SISB.Web.Service.csproj
```

The UI-to-Service base URL is configured as `http://localhost:5027` in `SISB.Web.UI/appsettings.json`, matching the Service HTTP launch profile. In Development, the internal Service endpoint accepts this local HTTP request; outside Development, HTTPS redirection is enabled. Keep the Service bound to a trusted network and use HTTPS in deployed environments.

### Start the applications

Run these in separate terminals:

```powershell
cd SISB.ML
.\.venv315\Scripts\Activate.ps1
python -m uvicorn app.main:app --reload --port 8000
```

```powershell
dotnet run --project SISB.Web.Service
```

```powershell
dotnet run --project SISB.Web.UI
```

The Service hosts both the Smart Reorder background worker and Gemini API endpoint. The UI's Assistant page posts questions to the MVC controller; the Gemini key remains server-side.

## Database migration

The entity `ReorderSuggestion` now has `IsAutoGenerated`. Scaffold and apply the migration from Visual Studio Package Manager Console:

```powershell
Add-Migration AddAutoGeneratedReorderFlag -Project SISB.DataAccess -StartupProject SISB.Web.UI
Update-Database -Project SISB.DataAccess -StartupProject SISB.Web.UI
```

## Run the application

Keep the Python API running. In separate terminals, run:

```powershell
dotnet run --project SISB.Web.Service
```

```powershell
dotnet run --project SISB.Web.UI
```

The Web.Service worker evaluates products on startup and then at the configured interval. The UI provides a manual Refresh action. Draft purchase orders are grouped by supplier but are never approved or emailed automatically.

## Forecasting limitations

The Kaggle model predicts store-by-product-family demand, not SKU-level demand. SISB aggregates mapped category sales and allocates the family prediction to each product using its recent share of family sales. This is a transfer prototype, not a SKU-trained production model.

The Kaggle training data ends in 2017, so modern-date predictions are out of the training period and require backtesting on SISB sales data. The current SISB stock field is product-level, not warehouse-specific. Future promotions are treated as zero. Products without recent sales can receive a zero share of family demand and need manual review.
