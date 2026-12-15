param(
    [Parameter(Mandatory = $false)]
    [string]$ProjectRoot = "."
)

$ErrorActionPreference = "Stop"
$PackageRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$Root = (Resolve-Path $ProjectRoot).Path

if (-not (Test-Path (Join-Path $Root "SISB.slnx")) -and -not (Test-Path (Join-Path $Root "SISB.sln"))) {
    throw "ProjectRoot must be the SISB solution root (SISB.slnx or SISB.sln not found)."
}

function Copy-PackageFolder([string]$RelativeSource, [string]$RelativeTarget) {
    $source = Join-Path $PackageRoot $RelativeSource
    $target = Join-Path $Root $RelativeTarget
    New-Item -ItemType Directory -Force -Path $target | Out-Null
    Copy-Item -Path (Join-Path $source "*") -Destination $target -Recurse -Force
}

Copy-PackageFolder "SISB.ML" "SISB.ML"
Copy-PackageFolder "SISB.Entities/Forecasting" "SISB.Entities/Forecasting"
Copy-PackageFolder "SISB.DataAccess/Interface" "SISB.DataAccess/Interface"
Copy-PackageFolder "SISB.DataAccess/Implementation" "SISB.DataAccess/Implementation"
Copy-PackageFolder "SISB.Facade/Interface" "SISB.Facade/Interface"
Copy-PackageFolder "SISB.Facade/Implementation" "SISB.Facade/Implementation"
Copy-PackageFolder "SISB.Web.Service/Controllers" "SISB.Web.Service/Controllers"

$enumPath = Join-Path $Root "SISB.Entities/ForecastMethod.cs"
Copy-Item (Join-Path $PackageRoot "SISB.Entities/ForecastMethod.cs.updated") $enumPath -Force

$diPath = Join-Path $Root "SISB.Facade/DependencyInjection.cs"
if (-not (Test-Path $diPath)) { throw "Could not find $diPath" }
$di = Get-Content $diPath -Raw
if ($di -notmatch "IDemandForecastRepository") {
    $registrations = @'
            services.AddScoped<IDemandForecastRepository, DemandForecastRepository>();
            services.AddScoped<IDemandForecastFacade, DemandForecastFacade>();

'@
    if ($di -notmatch "return services;") { throw "Could not locate return services; in DependencyInjection.cs" }
    $di = $di.Replace("            return services;", $registrations + "            return services;")
    Set-Content -Path $diPath -Value $di -Encoding UTF8
}

$programPath = Join-Path $Root "SISB.Web.Service/Program.cs"
if ((Test-Path $programPath) -and -not (Test-Path "$programPath.before-sisb-ml.bak")) {
    Copy-Item $programPath "$programPath.before-sisb-ml.bak" -Force
}
Copy-Item (Join-Path $PackageRoot "SISB.Web.Service/Program.cs") $programPath -Force

$appSettingsPath = Join-Path $Root "SISB.Web.Service/appsettings.json"
if (Test-Path $appSettingsPath) {
    $settings = Get-Content $appSettingsPath -Raw | ConvertFrom-Json
} else {
    $settings = [pscustomobject]@{}
}
if (-not ($settings.PSObject.Properties.Name -contains "DemandForecasting")) {
    $template = Get-Content (Join-Path $PackageRoot "SISB.Web.Service/appsettings.DemandForecasting.template.json") -Raw | ConvertFrom-Json
    $settings | Add-Member -MemberType NoteProperty -Name DemandForecasting -Value $template.DemandForecasting -Force
}
$settings | ConvertTo-Json -Depth 100 | Set-Content -Path $appSettingsPath -Encoding UTF8

Write-Host "SISB XGBoost integration files copied." -ForegroundColor Green
Write-Host "Copy the trained .joblib from your Kaggle artifact ZIP into SISB.ML/artifacts."
Write-Host "Configure DemandForecasting:KaggleStoreNumber and CategoryFamilyCodes in appsettings.json."
