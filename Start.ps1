$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
& "$PSScriptRoot\Setup.ps1"
Write-Host 'MedLedger: https://localhost:7043/'
Write-Host 'Swagger: https://localhost:7043/swagger'
dotnet run --no-build --project Api --launch-profile 'EMR HTTPS'
if ($LASTEXITCODE -ne 0) { throw 'API failed.' }
