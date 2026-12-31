# Run tests with Coverlet (XPlat Code Coverage) and, if ReportGenerator
# is installed, build an HTML report under coverage-report/.
$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot

if (Test-Path TestResults) { Remove-Item -Recurse -Force TestResults }

dotnet test Genealogy.sln --settings coverage.runsettings --collect:"XPlat Code Coverage" --results-directory TestResults
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

$reports = Get-ChildItem -Recurse TestResults -Filter coverage.cobertura.xml
Write-Host "Coverage files:"
$reports | ForEach-Object { Write-Host "  $($_.FullName)" }

if (Get-Command reportgenerator -ErrorAction SilentlyContinue) {
    reportgenerator "-reports:TestResults/**/coverage.cobertura.xml" "-targetdir:coverage-report" "-reporttypes:Html;TextSummary"
    Get-Content coverage-report/Summary.txt
    Write-Host "HTML report: coverage-report/index.html"
} else {
    Write-Host "Optional HTML report: dotnet tool install -g dotnet-reportgenerator-globaltool"
    Write-Host "Then re-run this script."
}
