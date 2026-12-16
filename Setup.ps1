$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot
$project = ".\Api\Api.csproj"
# Keep keys stable across runs. Never store credentials in repository.
function Set-SecretIfMissing($name, $value) {
    $existing = dotnet user-secrets list --project $project
    if ($LASTEXITCODE -ne 0) { throw "Cannot read user secrets." }
    if (-not ($existing -match ("^" + [regex]::Escape($name) + " = "))) {
        dotnet user-secrets set $name $value --project $project
        if ($LASTEXITCODE -ne 0) { throw "Cannot save $name" }
    }
}
function New-Key {
    $bytes = New-Object byte[] 32
    $rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
    try { $rng.GetBytes($bytes) } finally { $rng.Dispose() }
    [Convert]::ToBase64String($bytes)
}
Set-SecretIfMissing "EMR_DB" "Server=(localdb)\MSSQLLocalDB;Database=SecureEmrDemo;Integrated Security=True;Encrypt=True;TrustServerCertificate=True"
foreach ($name in @("EMR_JWT_KEY","EMR_DATA_KEY","EMR_AUDIT_KEY")) { Set-SecretIfMissing $name (New-Key) }
foreach ($name in @("ADMIN","REGISTRAR","DOCTOR_A","DOCTOR_B","AUDITOR")) { Set-SecretIfMissing "EMR_SEED_$name" (New-Key) }
dotnet dev-certs https --trust
if ($LASTEXITCODE -ne 0) { throw "HTTPS certificate setup failed." }
dotnet run --project $project --launch-profile "EMR HTTPS" -- --init
if ($LASTEXITCODE -ne 0) { throw "Database initialization failed." }
Write-Host "Setup done. Start API with F5 or dotnet run --project Api --launch-profile 'EMR HTTPS'."
Write-Host "Demo passwords are available locally: dotnet user-secrets list --project Api (do not share)."
