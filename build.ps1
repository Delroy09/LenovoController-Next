param(
    [string]$Version = ""
)

$ErrorActionPreference = "Stop"

$zipName = "LenovoController-Next.zip"
if (-not [string]::IsNullOrWhiteSpace($Version)) {
    $Version = "v" + ($Version.Trim() -replace '^[vV]', '')
    $zipName = "LenovoController-Next-$Version.zip"
}

if (Test-Path "source/bin/Release") {
    Remove-Item -Path "source/bin/Release" -Recurse -Force
}
if (Test-Path "source/bin/LenovoController-Next") {
    Remove-Item -Path "source/bin/LenovoController-Next" -Recurse -Force
}
if (Test-Path $zipName) {
    Remove-Item -Path $zipName -Force
}

msbuild source/LenovoController.sln /restore /p:Configuration=Release /m /verbosity:normal
if ($LASTEXITCODE -ne 0) {
    exit $LASTEXITCODE
}

Rename-Item -Path "source/bin/Release" -NewName "LenovoController-Next"
Compress-Archive -Path "source/bin/LenovoController-Next" -DestinationPath $zipName -Force
