$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot

Write-Host "MDMS Phase 2 setup - existing Neon connection string is read from Backend API User Secrets."
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) { throw ".NET 10 SDK is required." }

$toolList = dotnet tool list --global
if ($toolList -notmatch "dotnet-ef") {
    dotnet tool install --global dotnet-ef --version 10.0.0
} else {
    dotnet tool update --global dotnet-ef --version 10.0.0
}

$existingJwt = dotnet user-secrets list --project Backend/MDMS.API | Select-String "^Jwt:SigningKey"
if (-not $existingJwt) {
    $bytes = New-Object byte[] 48
    $rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
    $rng.GetBytes($bytes)
    $rng.Dispose()
    $jwtKey = [Convert]::ToBase64String($bytes)
    dotnet user-secrets set "Jwt:SigningKey" $jwtKey --project Backend/MDMS.API
    if ($LASTEXITCODE -ne 0) { throw "Could not save Jwt:SigningKey." }
} else {
    Write-Host "Existing Jwt:SigningKey found; keeping it unchanged."
}

dotnet restore MDMS.sln
if ($LASTEXITCODE -ne 0) { throw "NuGet restore failed." }
dotnet build MDMS.sln
if ($LASTEXITCODE -ne 0) { throw "Build failed. Fix compiler errors before migrating." }

$migrationDir = Join-Path $PSScriptRoot "Backend/MDMS.Infrastructure/PostgreSql/Migrations"
$phase2Migration = Get-ChildItem $migrationDir -Filter "*Phase2IdentityAndOperations*.cs" -ErrorAction SilentlyContinue
if (-not $phase2Migration) {
    dotnet ef migrations add Phase2IdentityAndOperations --project Backend/MDMS.Infrastructure --startup-project Backend/MDMS.API --output-dir PostgreSql/Migrations
    if ($LASTEXITCODE -ne 0) { throw "Phase 2 migration generation failed." }
} else {
    Write-Host "Phase 2 migration already exists; skipping migration generation."
}

dotnet ef database update --project Backend/MDMS.Infrastructure --startup-project Backend/MDMS.API
if ($LASTEXITCODE -ne 0) { throw "Database migration failed. Existing Phase 1 records are not intentionally dropped." }

$env:ASPNETCORE_ENVIRONMENT = "Development"
dotnet run --project Backend/MDMS.API -- --seed
if ($LASTEXITCODE -ne 0) { throw "Development seed failed." }

Write-Host ""
Write-Host "Phase 2 database setup finished."
Write-Host "Development login password: ChangeMe!2026"
Write-Host "Enterprise: sana.iyer@example.test"
Write-Host "Zone Admin: zone1.admin@example.test (other zones: zone2/zone3/zone4.admin@example.test)"
Write-Host "Customer: asha.kapoor@example.test"
Write-Host "Configure SMTP User Secrets to enable account setup and password reset emails."
