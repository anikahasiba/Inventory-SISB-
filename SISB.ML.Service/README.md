# SISB XGBoost Demand Forecast Service

This folder contains the Python ML service for a recursive 7-day product-demand forecast. It is intentionally separate from the existing .NET projects.

## Architecture

- SISB.Web.UI remains the MVC presentation layer.
- SISB.Web.Service remains the .NET API/orchestration layer.
- SISB.ML.Service loads SISB sales history from SQL Server, trains the XGBoost model and serves predictions through FastAPI.
- SQL Server remains the source of truth.

The .NET service calls FastAPI. The browser must never call FastAPI directly or receive the ML service key.

## 1. Prerequisites

- Python 3.11 or later.
- SQL Server and the SISBDb database.
- Microsoft ODBC Driver 18 for SQL Server on the machine running FastAPI.
- A SQL Server login for the ML service with SELECT permission only on Products, Sales, SaleItems and SaleReturnItems.

## 2. Create the Python environment (Windows PowerShell)

Run these commands from the repository root:

    cd SISB.ML.Service
    py -3.11 -m venv .venv
    .\.venv\Scripts\Activate.ps1
    python -m pip install --upgrade pip
    pip install -r requirements.txt
    Copy-Item .env.example .env

Edit .env and set:
- SISB_SQLSERVER_CONNECTION_STRING to the SQL Server connection string.
- SISB_ML_API_KEY to a long random secret.

For a local SQL Express instance using Windows authentication, the connection string normally looks like:

    DRIVER={ODBC Driver 18 for SQL Server};SERVER=.\SQLEXPRESS;DATABASE=SISBDb;Trusted_Connection=yes;TrustServerCertificate=yes;

Use the actual SQL Server instance and database name on your PC. Do not commit .env.

Generate a random API key with:

    python -c "import secrets; print(secrets.token_urlsafe(48))"

## 3. Train the XGBoost model

From the SISB.ML.Service folder with the virtual environment activated:

    python -m training.train_model

Training reads up to the most recent 730 days of eligible sales, creates a continuous daily series for each active product, evaluates a chronological 7-day holdout, then trains the final model on all available rows.

The model and validation metadata are written to artifacts/. Generated model files are ignored by Git and must be trained separately on each development machine.

## 4. Run FastAPI

    uvicorn app.main:app --reload --host 127.0.0.1 --port 8000

Check service health at http://127.0.0.1:8000/health and interactive API documentation at http://127.0.0.1:8000/docs.

The prediction endpoint is:

    POST http://127.0.0.1:8000/api/forecast/products/{product_id}

Request JSON:

    {"horizon_days": 7}

Required header:

    X-SISB-ML-KEY: same value as SISB_ML_API_KEY

## 5. Configure the .NET service

From the repository root, set the FastAPI URL and the same ML service key in SISB.Web.Service User Secrets:

    dotnet user-secrets set "ForecastApi:BaseUrl" "http://127.0.0.1:8000/" --project SISB.Web.Service
    dotnet user-secrets set "ForecastApi:InternalApiKey" "PASTE_THE_SAME_RANDOM_KEY_HERE" --project SISB.Web.Service

The key in ForecastApi:InternalApiKey must exactly match SISB_ML_API_KEY in the FastAPI .env file.

The existing UI-to-.NET authentication remains unchanged. SISB.Web.UI calls the .NET endpoint using AssistantApi:BaseUrl and X-SISB-Internal-Key.

## 6. Start the applications

Terminal 1, from the repository root:

    dotnet run --project SISB.Web.Service

Terminal 2, from SISB.ML.Service with its virtual environment activated:

    uvicorn app.main:app --reload --host 127.0.0.1 --port 8000

Terminal 3, from the repository root:

    dotnet run --project SISB.Web.UI

The .NET forecasting endpoint is:

    POST https://localhost:7277/api/forecast/products/{product_id}/demand

Use the actual HTTPS or HTTP port printed by your SISB.Web.Service launch profile. Supply the existing UI-to-service header X-SISB-Internal-Key. The request can have an empty JSON object body.

## Data and modelling decisions

- Eligible sale statuses are Confirmed, Partially Returned and Returned. Draft and Voided sales are excluded.
- ReturnItem quantities are subtracted from the original SaleItem quantity on the original sale date. This is net sold demand, not gross checkout volume.
- Days with no sales are filled with zero.
- The model is global across products. ProductId is one-hot encoded; calendar, lag and rolling-window features are shared.
- The forecast is recursive: each predicted day becomes an input for the next day.
- The training job holds out the last seven calendar days for evaluation before fitting the saved model on all available observations.
- Forecasting currently requires at least 60 calendar days of product history and sales on at least three days.
- MAE, RMSE and WAPE are reported as holdout metrics. They are evaluation metrics, not guaranteed error bounds.
- This first vertical slice returns predictions through the .NET API. It does not yet write to ForecastResults or replace the placeholder Forecast dashboard.
- Predictions are advisory. Do not automatically create purchase orders or adjust stock from a forecast without a separate approval workflow.

## Tests

From SISB.ML.Service with the virtual environment activated:

    pytest -q

## Troubleshooting

- If pyodbc cannot find the driver, install Microsoft ODBC Driver 18 for SQL Server.
- If SQL authentication fails, verify the server name, database name, Windows account permissions and connection string.
- If FastAPI returns 503 saying the model is not trained, run python -m training.train_model.
- If a product returns 422, verify it has at least 60 calendar days and at least three days with positive net sales.
- If the .NET API returns a configuration error, check ForecastApi:BaseUrl and ForecastApi:InternalApiKey in SISB.Web.Service User Secrets.
