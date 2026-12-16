$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
dotnet run --project Tests
if ($LASTEXITCODE -ne 0) { throw 'Security tests failed.' }
dotnet list Api/Api.csproj package --vulnerable --include-transitive
if ($LASTEXITCODE -ne 0) { throw 'Dependency audit failed.' }
