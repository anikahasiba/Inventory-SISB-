# Retired installer
# The Smart Reorder integration is now wired directly into the existing SISB projects.
# Running the old copy-based installer would overwrite Program.cs and shared layout files.

Write-Warning "This installer is retired. Pull the feature/sisb-automatic-smart-reorder branch and use the existing SISB projects."
Write-Host "Smart Reorder is hosted by SISB.Web.Service; its UI is SISB.Web.UI." -ForegroundColor Cyan
Write-Host "Do not run the previous file-copy installer." -ForegroundColor Yellow
exit 0
