# SmartStock (.NET 10) setup

## Runtime

The repository targets **.NET 10**. Restore and run it with the .NET 10 SDK.

## Database

Set the SQL Server connection string using User Secrets or an environment variable:

```powershell
dotnet user-secrets --project SISB.Web.UI set "ConnectionStrings:DefaultConnection" "Server=.;Database=SmartStockDb;Trusted_Connection=True;TrustServerCertificate=True"
```

Apply the EF Core migrations from the solution directory using the DataAccess context and the Web UI startup project:

```powershell
dotnet ef database update --project SISB.DataAccess --startup-project SISB.Web.UI --context ApplicationDbContext
```

## First Owner account

Public self-registration is intentionally disabled. On first startup, the application creates the Owner role and first Owner account only when no active Owner exists. Configure the initial Owner using User Secrets before starting the application:

```powershell
dotnet user-secrets --project SISB.Web.UI set "BootstrapOwner:FullName" "System Owner"
dotnet user-secrets --project SISB.Web.UI set "BootstrapOwner:Email" "owner@your-business.example"
dotnet user-secrets --project SISB.Web.UI set "BootstrapOwner:Password" "<use-a-unique-strong-password>"
```

For deployment, use the equivalent environment variables or your host's secret manager:

- `BootstrapOwner__FullName`
- `BootstrapOwner__Email`
- `BootstrapOwner__Password`
- `ConnectionStrings__DefaultConnection`

Do not commit real passwords, API keys, or SMTP credentials to source control. Once the first active Owner exists, the bootstrap credentials are no longer used.

## Password recovery email

Forgot-password email requires SMTP configuration. Add these values to User Secrets, environment variables, or a deployment secret store:

- `Smtp__Host`
- `Smtp__Port` (defaults to 587)
- `Smtp__FromAddress`
- `Smtp__EnableSsl` (defaults to true)
- `Smtp__Username` (optional, depending on provider)
- `Smtp__Password` (optional, depending on provider)

For example:

```powershell
dotnet user-secrets --project SISB.Web.UI set "Smtp:Host" "smtp.your-provider.example"
dotnet user-secrets --project SISB.Web.UI set "Smtp:Port" "587"
dotnet user-secrets --project SISB.Web.UI set "Smtp:FromAddress" "no-reply@your-business.example"
dotnet user-secrets --project SISB.Web.UI set "Smtp:EnableSsl" "true"
```

If SMTP is not configured, core inventory functions remain available but password reset email cannot be sent.

## Roles

The application uses the SRS roles:

- **Owner**: user administration, settings, audit log, and full business oversight.
- **Manager**: daily inventory, purchasing/receiving, approvals, reports, and AI functions.
- **Sales Staff**: sales, stock availability, and own sales history; stock adjustments/counts require Manager/Owner approval.

New staff accounts are created by an Owner from User Management. Accounts are deactivated rather than deleted so historical transactions retain their user references.
