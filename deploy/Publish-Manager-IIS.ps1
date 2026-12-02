param([string]$OutputPath = (Join-Path $PSScriptRoot '..\publish\manager'))
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$web = Join-Path $root 'src\Manager.Web'
$api = Join-Path $root 'src\Manager.Api'
$OutputPath = [IO.Path]::GetFullPath($OutputPath)
Push-Location $web
try {
 npm install --no-audit --no-fund
 if ($LASTEXITCODE -ne 0) { throw 'npm install failed' }
 npm run build
 if ($LASTEXITCODE -ne 0) { throw 'React build failed' }
} finally { Pop-Location }
dotnet publish (Join-Path $api 'Manager.Api.csproj') -c Release -o $OutputPath
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish failed' }
$www = Join-Path $OutputPath 'wwwroot'
New-Item -ItemType Directory -Force $www | Out-Null
Copy-Item (Join-Path $web 'dist\*') $www -Recurse -Force
Write-Host "Published: $OutputPath"
