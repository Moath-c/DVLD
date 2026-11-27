param([string]$Server='local0',[switch]$VerifyUi,[string]$CaptureDirectory)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot
$database='DVLD_Portfolio_Phase4Test_' + [guid]::NewGuid().ToString('N').Substring(0,12)
$staging=Join-Path ([IO.Path]::GetTempPath()) $database
$scripts=Join-Path $staging 'Database'
New-Item -ItemType Directory -Path $scripts | Out-Null
$encoding=New-Object System.Text.UTF8Encoding $false
foreach ($script in @('InitializeQuality','InitializeBackend','Initialize','00_create_database','01_schema','02_integrity','03_reference_data','04_views_and_access','05_demo_data','06_verify','07_verify_reexecution','08_backend','09_quality','10_iso_countries')) {
    $text=[IO.File]::ReadAllText((Join-Path $root "Database/$script.sql"))
    [IO.File]::WriteAllText((Join-Path $scripts "$script.sql"),$text.Replace('DVLD_Portfolio',$database),$encoding)
}
$countryCheck=[IO.File]::ReadAllText((Join-Path $PSScriptRoot 'VerifyCountryCatalog.sql'))
[IO.File]::WriteAllText((Join-Path $staging 'VerifyCountryCatalog.sql'),$countryCheck.Replace('DVLD_Portfolio',$database),$encoding)
Push-Location $staging
try {
    & sqlcmd -S $Server -E -C -b -i 'Database/InitializeQuality.sql'
    if ($LASTEXITCODE -ne 0) { throw 'Isolated SQL setup failed.' }
    & sqlcmd -S $Server -E -C -b -i 'VerifyCountryCatalog.sql'
    if ($LASTEXITCODE -ne 0) { throw 'Country catalog verification failed.' }
} finally { Pop-Location }

Write-Output "Isolated database retained for inspection: $database"
& dotnet build (Join-Path $PSScriptRoot 'DVLD.Tests.csproj') -c Release --nologo
if ($LASTEXITCODE -ne 0) { throw 'Test build failed.' }
& dotnet build (Join-Path $root 'DVLD.sln') -c Release --nologo
if ($LASTEXITCODE -ne 0) { throw 'Release build failed.' }
$testProgram=Join-Path $PSScriptRoot 'bin/Release/net48/DVLD.Tests.exe'
$app=Join-Path $root 'DVLD.Presentation/bin/Release/net48/DVLD.Presentation.exe'
$connection="Data Source=$Server;Initial Catalog=$database;Integrated Security=True;Encrypt=True;TrustServerCertificate=True;Connect Timeout=5"

$previousCaptures=$env:DVLD_TEST_CAPTURES
try {
    if ($CaptureDirectory) { $env:DVLD_TEST_CAPTURES=[IO.Path]::GetFullPath($CaptureDirectory) }
    if ($VerifyUi) { & $testProgram $connection $app }
    else { & $testProgram $connection }
    if ($LASTEXITCODE -ne 0) { throw 'DVLD verification failed.' }
} finally { $env:DVLD_TEST_CAPTURES=$previousCaptures }

Push-Location $staging
try {
    foreach($stage in @('05_demo_data','06_verify','07_verify_reexecution','InitializeQuality','06_verify')) {
        & sqlcmd -S $Server -E -C -b -i "Database/$stage.sql"
        if ($LASTEXITCODE -ne 0) { throw "SQL regression stage failed: $stage" }
    }
} finally { Pop-Location }
