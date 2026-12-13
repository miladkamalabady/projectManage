param([string]$ApplicationPath = $PSScriptRoot)
$ErrorActionPreference = "Stop"
$ApplicationPath = (Resolve-Path $ApplicationPath).Path
$deps = Join-Path $ApplicationPath "Vezarati.Api.deps.json"
$config = Join-Path $ApplicationPath "Vezarati.Api.runtimeconfig.json"
$probe = Join-Path $ApplicationPath "Vezarati.SqlClientCheck.dll"
foreach ($file in @($deps, $config, $probe, (Join-Path $ApplicationPath "Microsoft.Data.SqlClient.dll"))) {
    if (-not (Test-Path $file)) { throw "Required publish file missing: $file" }
}
Write-Host "Checking the SQL driver using the application's own dependency and runtime files."
Write-Host "No database connection will be opened."
& dotnet exec --depsfile $deps --runtimeconfig $config $probe --expect-windows
if ($LASTEXITCODE -ne 0) { throw "SqlClient check failed. Verify the IIS physical path, the complete publish output and the process architecture." }
