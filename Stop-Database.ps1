Set-Location $PSScriptRoot
& ".\.local\postgres\bin\pg_ctl.exe" stop -D ".\.local\data" -m fast -w
