param(
    [string]$Version = "1.0.0",
    [switch]$CreateInstaller,
    [switch]$CreateZip
)

$ErrorActionPreference = "Stop"

Write-Host "========================================" -ForegroundColor Cyan
Write-Host "  Audio Router Release Build" -ForegroundColor Cyan
Write-Host "  Version: $Version" -ForegroundColor Cyan
Write-Host "========================================" -ForegroundColor Cyan
Write-Host ""

Write-Host "[1/5] Cleaning previous builds..." -ForegroundColor Yellow
if (Test-Path "publish") { Remove-Item -Recurse -Force "publish" }
if (Test-Path "installer-output") { Remove-Item -Recurse -Force "installer-output" }

Write-Host "[2/5] Restoring dependencies..." -ForegroundColor Yellow
dotnet restore AudioRouter/AudioRouter.csproj

Write-Host "[3/5] Building release..." -ForegroundColor Yellow
dotnet publish AudioRouter/AudioRouter.csproj `
    -c Release `
    -r win-x64 `
    --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:Version=$Version `
    -o publish

if ($LASTEXITCODE -ne 0) {
    Write-Host "Build failed!" -ForegroundColor Red
    exit 1
}

Write-Host "Build successful!" -ForegroundColor Green
Write-Host ""

if ($CreateZip) {
    Write-Host "[4/5] Creating portable zip..." -ForegroundColor Yellow
    $zipName = "AudioRouter-$Version-portable-win-x64.zip"
    if (Test-Path $zipName) { Remove-Item $zipName }
    Compress-Archive -Path publish/* -DestinationPath $zipName
    Write-Host "Created: $zipName" -ForegroundColor Green
} else {
    Write-Host "[4/5] Skipping zip creation (use -CreateZip to enable)" -ForegroundColor Gray
}

if ($CreateInstaller) {
    Write-Host "[5/5] Creating installer..." -ForegroundColor Yellow
    
    $issContent = Get-Content "installer.iss" -Raw
    $issContent = $issContent -replace '#define MyAppVersion ".*"', "#define MyAppVersion `"$Version`""
    $issContent | Set-Content "installer.iss"
    
    $innoSetupPaths = @(
        "C:\Program Files (x86)\Inno Setup 6\ISCC.exe",
        "C:\Program Files\Inno Setup 6\ISCC.exe"
    )
    
    $innoSetup = $null
    foreach ($path in $innoSetupPaths) {
        if (Test-Path $path) {
            $innoSetup = $path
            break
        }
    }
    
    if ($innoSetup) {
        & $innoSetup installer.iss
        if ($LASTEXITCODE -eq 0) {
            $installerName = "AudioRouter-$Version-Setup.exe"
            if (Test-Path "installer-output/AudioRouter-Setup.exe") {
                Move-Item "installer-output/AudioRouter-Setup.exe" $installerName -Force
                Write-Host "Created: $installerName" -ForegroundColor Green
            }
        } else {
            Write-Host "Installer creation failed!" -ForegroundColor Red
        }
    } else {
        Write-Host "Inno Setup not found!" -ForegroundColor Red
        Write-Host "Download from: https://jrsoftware.org/isdl.php" -ForegroundColor Yellow
    }
} else {
    Write-Host "[5/5] Skipping installer creation (use -CreateInstaller to enable)" -ForegroundColor Gray
}

Write-Host ""
Write-Host "========================================" -ForegroundColor Cyan
Write-Host "  Build Complete!" -ForegroundColor Cyan
Write-Host "========================================" -ForegroundColor Cyan
Write-Host ""
Write-Host "Output files:" -ForegroundColor White
Write-Host "  - publish/AudioRouter.exe (portable executable)" -ForegroundColor White

if (Test-Path "AudioRouter-$Version-portable-win-x64.zip") {
    Write-Host "  - AudioRouter-$Version-portable-win-x64.zip" -ForegroundColor White
}

if (Test-Path "AudioRouter-$Version-Setup.exe") {
    Write-Host "  - AudioRouter-$Version-Setup.exe (installer)" -ForegroundColor White
}

Write-Host ""
Write-Host "Usage examples:" -ForegroundColor Gray
Write-Host "  .\build-release.ps1 -Version 1.0.0 -CreateZip" -ForegroundColor Gray
Write-Host "  .\build-release.ps1 -Version 1.0.0 -CreateInstaller" -ForegroundColor Gray
Write-Host "  .\build-release.ps1 -Version 1.0.0 -CreateZip -CreateInstaller" -ForegroundColor Gray
