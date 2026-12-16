$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot
$project = ".\Api\Api.csproj"
$port = 55432
$local = Join-Path $PSScriptRoot ".local"
$pg = Join-Path $local "postgres"
$data = Join-Path $local "data"
$log = Join-Path $local "postgres.log"
function Invoke-Checked([string]$command, [string[]]$arguments) {
    & $command @arguments
    if ($LASTEXITCODE -ne 0) { throw "$command failed (exit $LASTEXITCODE)." }
}
function New-Hex {
    $bytes = New-Object byte[] 32
    $rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
    try { $rng.GetBytes($bytes) } finally { $rng.Dispose() }
    return ([BitConverter]::ToString($bytes) -replace '-', '').ToLowerInvariant()
}
function Get-Secret([string]$name, [string]$default) {
    $lines = & dotnet user-secrets list --project $project
    if ($LASTEXITCODE -ne 0) { throw "Cannot read local secrets." }
    foreach($line in $lines) {
        if ($line.StartsWith("$name = ")) { return $line.Substring($name.Length+3) }
    }
    & dotnet user-secrets set $name $default --project $project | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "Cannot save local secrets." }
    return $default
}
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) { throw "Install .NET 10 SDK or newer." }
$sdks = & dotnet --list-sdks
if (-not ($sdks -match '^(10|11|12)\.')) { throw "Install .NET 10 SDK or newer." }
if (-not ((& dotnet --list-runtimes) -match '^Microsoft.AspNetCore.App 10\.')) { throw "Install ASP.NET Core 10 Runtime." }
New-Item -ItemType Directory -Force $local | Out-Null
if (-not (Test-Path (Join-Path $pg "bin\postgres.exe"))) {
    Write-Host "Downloading pinned PostgreSQL 17.12 x64 portable test binaries..."
    $jar = Join-Path $local "postgres.jar"
    $url = "https://repo.maven.apache.org/maven2/io/zonky/test/postgres/embedded-postgres-binaries-windows-amd64/17.12.0/embedded-postgres-binaries-windows-amd64-17.12.0.jar"
    Invoke-WebRequest -UseBasicParsing $url -OutFile $jar
    if ((Get-FileHash $jar -Algorithm SHA256).Hash.ToLowerInvariant() -ne "bebadbe868ed53adb1c12033a381e41005915205ea9fedaa2349f5467fa7016b") { throw "PostgreSQL archive checksum mismatch." }
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $archive = [IO.Compression.ZipFile]::OpenRead($jar)
    $txz = Join-Path $local "postgres.txz"
    try { [IO.Compression.ZipFileExtensions]::ExtractToFile($archive.GetEntry("postgres-windows-x86_64.txz"),$txz,$true) } finally { $archive.Dispose() }
    New-Item -ItemType Directory -Force $pg | Out-Null
    Invoke-Checked "tar.exe" @("-xf",$txz,"-C",$pg)
    Remove-Item $jar,$txz -Force
}
$ownerPassword = Get-Secret "EMR_OWNER_PASSWORD" (New-Hex)
$appPassword = Get-Secret "EMR_APP_PASSWORD" (New-Hex)
$owner = "Host=127.0.0.1;Port=$port;Database=secure_emr;Username=emr_owner;Password=$ownerPassword;SSL Mode=Disable"
$runtime = "Host=127.0.0.1;Port=$port;Database=secure_emr;Username=emr_app;Password=$appPassword;SSL Mode=Disable"
$null = Get-Secret "EMR_OWNER_DB" $owner
$null = Get-Secret "EMR_DB" $runtime
foreach($name in @("EMR_JWT_KEY","EMR_DATA_KEY","EMR_AUDIT_KEY")) {
    $bytes = New-Object byte[] 32
    $rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
    try { $rng.GetBytes($bytes) } finally { $rng.Dispose() }
    $null = Get-Secret $name ([Convert]::ToBase64String($bytes))
}
foreach($name in @("ADMIN","REGISTRAR","DOCTOR_A","DOCTOR_B","AUDITOR")) { $null = Get-Secret "EMR_SEED_$name" (New-Hex) }
$initdb = Join-Path $pg "bin\initdb.exe"
$ctl = Join-Path $pg "bin\pg_ctl.exe"
if (-not (Test-Path (Join-Path $data "PG_VERSION"))) {
    $pw = Join-Path $local "initial-password.tmp"
    try {
        [IO.File]::WriteAllText($pw,$ownerPassword,[Text.Encoding]::ASCII)
        Invoke-Checked $initdb @("-D",$data,"-U","emr_owner","--auth=scram-sha-256","--pwfile=$pw","--no-locale","-E","UTF8")
    } finally { Remove-Item $pw -Force -ErrorAction SilentlyContinue }
}
& $ctl status -D $data 2>$null
if ($LASTEXITCODE -ne 0) {
    Invoke-Checked $ctl @("start","-D",$data,"-l",$log,"-o","-h 127.0.0.1 -p $port","-w")
}
Invoke-Checked "dotnet" @("dev-certs","https","--trust")
Invoke-Checked "dotnet" @("build",$project)
$env:ASPNETCORE_ENVIRONMENT = "Development"
Invoke-Checked "dotnet" @("run","--no-build","--project",$project,"--no-launch-profile","--","--bootstrap")
try {
    $env:EMR_DB = $owner
    $env:EMR_GRANT_APP = "1"
    Invoke-Checked "dotnet" @("run","--no-build","--project",$project,"--no-launch-profile","--","--init")
} finally { Remove-Item Env:EMR_DB,Env:EMR_GRANT_APP -ErrorAction SilentlyContinue }
Write-Host "Setup complete. Start API with Start.ps1."
