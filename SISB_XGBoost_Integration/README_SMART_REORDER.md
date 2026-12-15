# Automatic Smart Reorder

The Smart Reorder feature preserves the existing layered project structure:

SISB.Entities -> SISB.DataAccess -> SISB.Facade -> SISB.Web.UI

## Automated workflow

- A hosted background service evaluates active products at startup and every configured interval (default: 6 hours).
- SISB categories mapped to the same Kaggle family are aggregated into one daily family series. The family-level forecast is allocated to each SKU using its share of mapped-family sales during the lookback window. This better matches the Kaggle store x family training target, but remains a transfer prototype that requires local backtesting.
- Reorder point = forecast demand during supplier lead time + safety stock.
- Inventory position = current on-hand stock + unreceived quantities in draft, approved or partially received purchase orders. Drafts count as planned inbound to prevent duplicate proposals while awaiting approval.
- Suggested order quantity covers lead-time demand + a further seven-day review window + safety stock, less inventory position.
- An open auto-generated suggestion is updated during future evaluations. An obsolete open auto-generated suggestion is removed.
- Dismissed suggestions are suppressed for 24 hours.
- Selected suggestions are grouped by supplier into draft purchase orders. Drafts must still be reviewed and approved on the Purchases page.

## Install

From the solution root:

    git pull origin feature/sisb-automatic-smart-reorder
    Set-ExecutionPolicy -Scope Process -ExecutionPolicy Bypass
    .\SISB_XGBoost_Integration\install.ps1 -ProjectRoot .

## Required configuration

Edit SISB.Web.UI/appsettings.json. Configure the same section in SISB.Web.Service/appsettings.json if you will also call its forecast endpoint.

- ApiBaseUrl: local FastAPI URL, normally http://127.0.0.1:8000/
- KaggleStoreNumber: a real Kaggle store_nbr from 1 to 54
- CategoryFamilyCodes: actual SISB CategoryId keys mapped to Kaggle family codes 0 to 32. Only map categories with a genuine semantic equivalent.
- HistoryDays: at least 28; default 90
- DefaultLeadTimeDays: fallback if supplier lead time is zero or unknown
- SafetyStockDays: additional demand buffer
- RefreshIntervalHours: background evaluation interval

Get SISB category ids with:

    SELECT CategoryId, Name, ParentCategoryId
    FROM dbo.Categories
    ORDER BY CategoryId;

Do not invent category mappings. Map only categories with a defensible equivalent Kaggle family.

## Database migration

The installer copies the migration and model snapshot. Apply it once:

    Update-Database -Project SISB.DataAccess -StartupProject SISB.Web.UI

## Run

Start FastAPI:

    cd SISB.ML
    .\.venv312\Scripts\Activate.ps1
    python -m uvicorn app.main:app --reload --port 8000

In a second terminal:

    dotnet restore
    dotnet build SISB.slnx
    dotnet run --project SISB.Web.UI

Open /Reorder/Index. Use Refresh AI suggestions for an immediate evaluation. Draft purchase orders are created in Purchases and require approval.
