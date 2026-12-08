#!/usr/bin/env bash
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
export DOTNET_ROOT="${DOTNET_ROOT:-$HOME/.dotnet}"
export PATH="$DOTNET_ROOT:$PATH"
OUT="$ROOT/publish/AGONEAdvisor"
rm -rf "$OUT"
dotnet publish "$ROOT/src/Advisor.Web/Advisor.Web.csproj" -c Release -o "$OUT"
mkdir -p "$OUT/data/knowledge"
cp -R "$ROOT/data/knowledge/"* "$OUT/data/knowledge/" || true
cat > "$OUT/web.config" << 'XML'
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <location path="." inheritInChildApplications="false">
    <system.webServer>
      <handlers>
        <add name="aspNetCore" path="*" verb="*" modules="AspNetCoreModuleV2" resourceType="Unspecified" />
      </handlers>
      <aspNetCore processPath="dotnet"
                  arguments=".\AGONEAdvisor.dll"
                  stdoutLogEnabled="true"
                  stdoutLogFile=".\logs\stdout"
                  hostingModel="OutOfProcess">
        <environmentVariables>
          <environmentVariable name="ASPNETCORE_ENVIRONMENT" value="Production" />
        </environmentVariables>
      </aspNetCore>
    </system.webServer>
  </location>
</configuration>
XML
mkdir -p "$OUT/logs"
echo "Published IIS package -> $OUT"
