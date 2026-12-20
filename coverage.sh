#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"

rm -rf TestResults coverage AccountWeb/coverage

dotnet tool restore

dotnet test AccountServer.sln --settings coverlet.runsettings --collect:"XPlat Code Coverage" --results-directory TestResults

# Front-end (Vitest) coverage; writes AccountWeb/coverage/cobertura-coverage.xml.
npm --prefix AccountWeb ci
npm --prefix AccountWeb run test:coverage

dotnet reportgenerator -reports:"TestResults/**/coverage.cobertura.xml;AccountWeb/coverage/cobertura-coverage.xml" -targetdir:coverage -reporttypes:"Html;MarkdownSummaryGithub;TextSummary"
cat coverage/Summary.txt
