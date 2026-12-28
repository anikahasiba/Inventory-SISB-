# AI Assistant — Setup and Run Guide

This guide explains how to configure, run, test and deploy the SmartStock AI Inventory Assistant in the existing SISB solution.

The Assistant uses the existing `SISB.Web.UI` and `SISB.Web.Service` applications. It does **not** require a separate .NET project or a separate Python AI service.

## 1. How the Assistant works

The request flow is:

1. An authenticated **Owner** or **Manager** opens the AI Assistant page in `SISB.Web.UI`.
2. The browser posts the question to the UI's `AssistantController`.
3. The UI server calls `SISB.Web.Service/api/assistant/ask` with the private `X-SISB-Internal-Key` header.
4. The Service reads the selected provider settings and, for SISB-related questions, builds a fresh read-only snapshot from the SISB database.
5. The Service sends the system instructions, recent conversation turns and current question to the configured Gemini or OpenAI-compatible provider. For Gemini, system instructions use the API's dedicated `systemInstruction` field. The current SISB read-only snapshot is refreshed for each business-data question.
6. The browser sends up to the last four question/answer exchanges during the current chat session so follow-up questions can refer to earlier turns. This in-memory context resets when the Assistant page is reloaded; saved history remains user-scoped in `AiChatLogs`.
7. The UI saves each question and answer in `AiChatLogs` for the signed-in user. A history-write failure does not discard an answer already returned by the provider.

The internal shared key is used only for server-to-server communication. It is not sent to browser JavaScript.

### Project responsibilities

| Project | Responsibility |
|---|---|
| `SISB.Web.UI` | Assistant page, user authentication/authorization, question handling, recent question history and Owner settings page. |
| `SISB.Web.Service` | Protected Assistant API, provider calls, provider-settings storage and read-only inventory snapshot. |
| `SISB.DataAccess` | Database access for inventory data and AI chat history. |
| `SISB.Entities` | `AiChatLog` and other application entities. |
| `SISB.Facade` | Existing data-access facade registrations used by the UI and Service. |

The `/MAssistant` route remains available for compatibility and redirects to the connected Assistant page.

## 2. Prerequisites

- .NET SDK 10, matching the target framework of `SISB.Web.UI` and `SISB.Web.Service`.
- SQL Server with the SISB database configured and reachable by both applications.
- A valid API key for the provider you plan to use (Google Gemini or an OpenAI-compatible API).
- Network access from the Service host to the selected provider endpoint.

Python and `SISB.ML` FastAPI are **not required for a chat request**. The same `SISB.Web.Service` process also hosts the Smart Reorder background worker; that worker may log ML-service errors when FastAPI is not running, but the Assistant API itself does not call the ML API.

From the repository root, verify the SDK and build:

```powershell
dotnet --info
dotnet restore
dotnet build SISB.slnx -c Release
```

## 3. Configure the private UI-to-Service key

The UI and Service projects already define separate User Secrets IDs:

- `SISB-Web-UI-Local`
- `SISB-Web-Service-Local`

Generate one strong random key and store the **same value** in both projects. Run this once from the repository root in PowerShell:

```powershell
$internalKey = [Convert]::ToBase64String(
    [System.Security.Cryptography.RandomNumberGenerator]::GetBytes(32)
)

dotnet user-secrets set "AssistantApi:InternalApiKey" $internalKey --project .\SISB.Web.Service\SISB.Web.Service.csproj
dotnet user-secrets set "AssistantApi:InternalApiKey" $internalKey --project .\SISB.Web.UI\SISB.Web.UI.csproj

Remove-Variable internalKey
```

Do not generate a different key for each project. The values must match exactly.

The Service rejects requests when the key is missing, shorter than 32 characters or different from the value received in the request header. Do not put the key in a committed `appsettings.json`, a Razor view, JavaScript, source control, screenshots or a public issue.

### Database connection

Both projects must be able to connect to the SISB database. The repository has a local SQL Express connection in its development configuration. For a different local or hosted database, store the connection string as a secret in **both** projects, using the same database:

```powershell
$connection = "YOUR_SQL_SERVER_CONNECTION_STRING"

dotnet user-secrets set "ConnectionStrings:DefaultConnection" $connection --project .\SISB.Web.Service\SISB.Web.Service.csproj
dotnet user-secrets set "ConnectionStrings:DefaultConnection" $connection --project .\SISB.Web.UI\SISB.Web.UI.csproj

Remove-Variable connection
```

Replace the placeholder locally; do not commit a real password or connection string.

## 4. Configure the Service URL

The UI calls the Service using `AssistantApi:BaseUrl` in `SISB.Web.UI/appsettings.json`. The current local value is:

```json
{
  "AssistantApi": {
    "BaseUrl": "http://localhost:5027"
  }
}
```

The HTTP launch profile for `SISB.Web.Service` listens at `http://localhost:5027`. The UI HTTP launch profile listens at `http://localhost:5080`; the HTTPS profile also provides `https://localhost:7065`.

For local development, the current `BaseUrl` can be kept as-is. If you change the Service port, update the UI setting to match. You can override it without editing a committed file:

```powershell
dotnet user-secrets set "AssistantApi:BaseUrl" "http://localhost:5027" --project .\SISB.Web.UI\SISB.Web.UI.csproj
```

For a deployed environment, set `AssistantApi:BaseUrl` to the Service's reachable **HTTPS** address. The Service API accepts HTTPS provider/service URLs, with HTTP allowed only for loopback/local development.

## 5. Configure the AI provider

The Owner configures the provider through the application. This is the recommended method because the Service validates and encrypts the credential before storing it.

1. Start the Service and UI as described in [Section 6](#6-start-the-applications).
2. Sign in using an account with the **Owner** role.
3. Open **Settings → AI assistant**.
4. Choose a provider.
5. Enter the provider's exact API base URL and a model ID currently enabled for your API key.
6. Enter the API key.
7. Click **Test connection**.
8. If the test succeeds, click **Save AI settings**.
9. Open **AI Assistant** and submit a simple test question.

### Google Gemini

Use:

- Provider: `Gemini`
- API base URL: `https://generativelanguage.googleapis.com`
- Model: an exact Gemini model ID currently available to your API key
- API key: your Google AI Studio / Gemini API key

Do not assume a model name shown in an old screenshot or an old configuration is still available. Check the provider's model list and use the exact current model ID.

The Gemini integration enables its Google Search tool for questions that need current information, changing facts, current software details, prices, regulations, news or explicit web research. Search grounding is only enabled for requests that the application identifies as requiring it.

Gemini system instructions are sent separately from user content. Conversation history is limited to eight recent messages (four exchanges) per active browser session and is validated by the Service before forwarding.

### OpenAI-compatible provider

Use:

- Provider: `OpenAICompatible`
- API base URL: the provider's OpenAI-compatible API root, for example `https://api.openai.com/v1`
- Model: the exact model ID supported by that endpoint
- API key: the provider's API key

The current implementation sends a request to `chat/completions` and reads `choices[0].message.content`. Choose an endpoint that supports that request/response format. The Gemini Google Search tool is not added to the OpenAI-compatible request path.

### Credential storage

- The API key is encrypted by ASP.NET Core Data Protection before it is saved to the Service settings file.
- The saved API key is never returned to the UI. The Settings page shows only whether a key is saved.
- Leave the API key field blank when editing settings to keep the existing key.
- When switching provider, enter the new provider's API key.
- Use **Test connection** before saving a changed provider or model.

The `Gemini:ApiKey` and `Gemini:Model` Service User Secrets are supported as a fallback for an initial Gemini setup when no provider settings have yet been saved. Configuring the provider in **Settings → AI assistant** is preferred.

Optional fallback configuration:

```powershell
dotnet user-secrets set "Gemini:ApiKey" "YOUR_GEMINI_API_KEY" --project .\SISB.Web.Service\SISB.Web.Service.csproj
dotnet user-secrets set "Gemini:Model" "YOUR_CURRENT_GEMINI_MODEL_ID" --project .\SISB.Web.Service\SISB.Web.Service.csproj
```

Never put the real API key in `appsettings.json` or commit it to Git.

## 6. Start the applications

Run each application in a separate PowerShell terminal from the repository root.

### Terminal 1 — SISB.Web.Service

```powershell
dotnet run --project .\SISB.Web.Service\SISB.Web.Service.csproj --launch-profile http
```

The Service should listen at:

`http://localhost:5027`

### Terminal 2 — SISB.Web.UI

```powershell
dotnet run --project .\SISB.Web.UI\SISB.Web.UI.csproj --launch-profile http
```

The UI should listen at:

`http://localhost:5080`

Open the UI, sign in, and navigate to **AI Assistant**. Owners and Managers can ask questions. Only Owners can change provider configuration in Settings.

## 7. What the Assistant can answer

The Assistant can answer general questions and give practical guidance. For SISB-related questions, it conditionally builds a fresh snapshot for that question.

The snapshot can include:

- Category and product information, on-hand stock, selling/purchase prices, WAC, reorder levels and preferred supplier names.
- Product batches and expiry information.
- Supplier names, payment terms, lead times and balances.
- Purchase orders, purchase-order lines and goods receipts.
- Sales, sale lines, returns and recent sales aggregates.
- Supplier payment detail and customer-payment aggregates.
- Stock movements, adjustments and approvals.
- Alerts, forecast results, reorder suggestions and stock counts.

The current snapshot policy uses all records for aggregate counts/totals where implemented, but limits each detailed table to at most the latest or first 100 rows. A detail list is therefore not a complete export of every historical record. The recent sales aggregate covers the last 30 days.

### Data excluded from the provider snapshot

The current implementation excludes:

- Customer names and contact details.
- Identity user identities and roles.
- User account identifiers.
- Passwords, credentials and authentication tokens.
- Permissions and permission mappings.
- Audit logs.
- AI chat logs.

Customer values may still be included as non-identifying aggregate totals. Supplier names and operational supplier information are included. Consider this data flow before enabling an external AI provider for a production database, and follow the business's privacy and data-handling requirements.

### Read-only behavior

The Assistant is read-only. It can explain data and make recommendations, but it cannot create or approve purchase orders, change stock, create sales, modify suppliers or update business records. Apply operational changes through the normal SISB workflows.

### Chat history

The UI stores each successful question and answer against the current user's Identity ID in `AiChatLogs`. The Assistant page displays that user's recent questions (up to 10). It does not expose another user's chat history.

## 8. API routes and access control

The UI routes include:

| Route | Purpose | Access |
|---|---|---|
| `/Assistant` | Open the Assistant page and recent questions. | Owner, Manager |
| `/Assistant/Ask` | UI form endpoint that forwards a question to the Service. | Owner, Manager |

The internal Service routes are:

| Service route | Purpose |
|---|---|
| `GET /api/assistant/settings` | Read non-secret provider settings and key status. |
| `PUT /api/assistant/settings` | Save provider settings. |
| `POST /api/assistant/test-connection` | Test a provider credential/model before saving. |
| `POST /api/assistant/ask` | Generate an answer. |

Each Service route requires the private `X-SISB-Internal-Key` header. Do not expose this credential in client-side code or call these Service endpoints directly from a browser.

## 9. Provider settings persistence and deployment

The Service writes its provider settings to `assistant-provider-settings.json` inside its settings directory. The protected API key depends on the ASP.NET Core Data Protection key ring.

The directory is selected in this order:

1. `AssistantApi:SettingsDirectory`, if configured.
2. Otherwise, the current service account's local application data directory, normally `%LOCALAPPDATA%\SISB\WebService` on Windows.
3. If no local application data directory is available, `App_Data` under the Service content root.

The Service creates a `DataProtectionKeys` subdirectory inside that settings directory. On Windows, the key ring is protected using DPAPI for the current Windows account.

For production hosting:

- Set `AssistantApi:BaseUrl` in the UI to the Service's private/reachable HTTPS URL.
- Supply the same `AssistantApi:InternalApiKey` to UI and Service through the host's secret/environment-variable configuration.
- Supply the same SISB database connection string to both applications.
- Set `AssistantApi:SettingsDirectory` to a persistent, writable location for the Service.
- Preserve and back up both `assistant-provider-settings.json` and the corresponding `DataProtectionKeys` directory together.
- On Windows, keep the same service identity that protects the key ring. If the identity or key ring is lost, the saved provider key may no longer be decryptable.
- On Linux/container hosting, mount the settings and Data Protection key directory on persistent storage and configure the platform's key-encryption mechanism. Do not rely on an ephemeral container filesystem.
- Keep the Service on a trusted/private network where possible; use HTTPS and firewall rules in deployed environments.
- Do not commit provider keys, the internal shared key, or protected settings files to Git.

Example environment variable names for a host that supports hierarchical .NET configuration:

```text
AssistantApi__BaseUrl
AssistantApi__InternalApiKey
AssistantApi__SettingsDirectory
ConnectionStrings__DefaultConnection
```

The double underscore (`__`) maps to the `.NET` configuration section separator (`:`).

## 10. Troubleshooting

| Symptom | Check |
|---|---|
| Settings page says it cannot connect to Service | Confirm `SISB.Web.Service` is running and `AssistantApi:BaseUrl` in the UI points to its actual address/port. |
| Service says service credentials are invalid | Confirm the same `AssistantApi:InternalApiKey` is configured in both UI and Service User Secrets/environment variables. Ensure the key is at least 32 characters. |
| Assistant is disabled or not configured | Open Settings as Owner, enable the Assistant, save a valid provider/model/key and test the connection. |
| Provider returns HTTP 401 or 403 | Check the provider API key, account access and model permission. Enter a new key in Settings and save it. |
| Provider returns HTTP 404 | Check the exact model ID and API base URL. A retired or unavailable model name will not work. |
| Provider returns HTTP 429 or 503 | Check provider quota/availability and retry later. The Service has retry handling for transient provider failures. |
| Provider test fails | Verify provider, HTTPS base URL, exact model ID, API key, provider quota and network access from the Service host. |
| Assistant returns timeout | Check connectivity and provider latency. The UI and Service have request timeouts; a slow provider may need a retry. |
| Settings key cannot be decrypted after restart/deployment | Restore the matching Data Protection key ring and keep the same protection identity (especially on Windows). |
| Assistant cannot find current SISB records | Verify both applications use the intended database and that the SISB database schema is up to date. The snapshot is read from the Service's database connection. |
| Smart Reorder logs ML errors while using Assistant | Smart Reorder is hosted in the same Service process. Its FastAPI dependency is separate from Assistant inference; check the ML API only if you also need Smart Reorder forecasting. |

## 11. Quick test checklist

- [ ] `dotnet build SISB.slnx -c Release` completes successfully.
- [ ] UI and Service use the same SISB database.
- [ ] The same private internal key is configured in UI and Service.
- [ ] `SISB.Web.Service` starts at the expected URL.
- [ ] `SISB.Web.UI` can reach the Service settings endpoint.
- [ ] The Owner can open **Settings → AI assistant**.
- [ ] Provider connection test succeeds.
- [ ] AI settings save successfully and show **Configured**.
- [ ] An Owner or Manager can ask a general question.
- [ ] An Owner or Manager can ask a SISB-specific question and receives an answer based on the database snapshot.
- [ ] The recent question is stored for the current user.
- [ ] A Manager cannot access Owner-only provider settings.
- [ ] A user cannot use the Assistant to modify stock or business records.

## 12. Important distinction: AI Assistant vs Smart Reorder

The AI Assistant and Smart Reorder are separate features, although both are hosted partly by `SISB.Web.Service`.

- **AI Assistant:** uses Gemini or an OpenAI-compatible provider for conversational responses and read-only SISB context.
- **Smart Reorder:** uses the separate `SISB.ML` FastAPI/XGBoost inference service to create replenishment suggestions and is documented in [SMART_REORDER.md](SMART_REORDER.md).

Starting the AI Assistant does not require the Python ML API. Running Smart Reorder forecasting does.
