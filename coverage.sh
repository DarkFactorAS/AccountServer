#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"

rm -rf TestResults coverage

dotnet tool restore

dotnet test AccountServer.sln --settings coverlet.runsettings --collect:"XPlat Code Coverage" --results-directory TestResults

if [ -f AccountWeb/package.json ] && grep -q '"test:coverage"' AccountWeb/package.json; then
  (cd AccountWeb && npm ci && npm run test:coverage)
fi

dotnet reportgenerator -reports:"TestResults/**/coverage.cobertura.xml;AccountWeb/coverage/cobertura-coverage.xml" -targetdir:coverage -reporttypes:"Html;MarkdownSummaryGithub;TextSummary"
cat coverage/Summary.txt
