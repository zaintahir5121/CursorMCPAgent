$ErrorActionPreference = "Stop"
$Root = Split-Path -Parent $PSScriptRoot
$Out = Join-Path $Root "publish\AGONEAdvisor"
if (Test-Path $Out) { Remove-Item $Out -Recurse -Force }
dotnet publish (Join-Path $Root "src\AGONEAdvisor.sln") -c Release -o $Out
New-Item -ItemType Directory -Force -Path (Join-Path $Out "data\knowledge") | Out-Null
Copy-Item -Recurse -Force (Join-Path $Root "data\knowledge\*") (Join-Path $Out "data\knowledge\")
$webConfig = @"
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
"@
Set-Content -Path (Join-Path $Out "web.config") -Value $webConfig -Encoding UTF8
New-Item -ItemType Directory -Force -Path (Join-Path $Out "logs") | Out-Null
Write-Host "Published IIS package -> $Out"
