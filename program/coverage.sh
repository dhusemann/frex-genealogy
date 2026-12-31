#!/usr/bin/env bash
# Run tests with Coverlet (XPlat Code Coverage) and, if ReportGenerator
# is installed, build an HTML report under coverage-report/.
set -euo pipefail
cd "$(dirname "$0")"

rm -rf TestResults

dotnet test Genealogy.sln --settings coverage.runsettings --collect:"XPlat Code Coverage" --results-directory TestResults

echo "Coverage files:"
find TestResults -name coverage.cobertura.xml -print

if command -v reportgenerator >/dev/null 2>&1; then
  reportgenerator "-reports:TestResults/**/coverage.cobertura.xml" "-targetdir:coverage-report" "-reporttypes:Html;TextSummary"
  cat coverage-report/Summary.txt
  echo "HTML report: coverage-report/index.html"
else
  echo "Optional HTML report: dotnet tool install -g dotnet-reportgenerator-globaltool"
  echo "Then re-run this script."
fi
