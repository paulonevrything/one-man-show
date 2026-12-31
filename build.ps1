param([string]$AtemInterop, [switch]$Installer)
$ErrorActionPreference = "Stop"
function Check-Exit {
    if ($LASTEXITCODE -ne 0) { throw "Build failed with $LASTEXITCODE" }
}
Set-Location $PSScriptRoot
Push-Location Web
try {
    npm ci
    Check-Exit
    npm test
    Check-Exit
    npm run offline
    Check-Exit
    npm run build
    Check-Exit
} finally { Pop-Location }
$props = @()
if ($AtemInterop) {
    $props += "-p:AtemInterop=$((Resolve-Path $AtemInterop).Path)"
}
dotnet test tests -c Release
Check-Exit
$target = Join-Path $PSScriptRoot "out/win-x64"
if (Test-Path $target) { Move-Item $target "$target-$(Get-Date -Format yyyyMMddHHmmss)" }
dotnet publish Bridge -r win-x64 --self-contained true -c Release -o $target @props
Check-Exit
dotnet publish Tray -r win-x64 --self-contained true -c Release -o $target
Check-Exit
dotnet publish Capture -r win-x64 --self-contained true -c Release -o (Join-Path $target "Capture")
Check-Exit
Copy-Item README.md,LICENSE,PHOTOS.md,NOTICES.md -Destination $target
Compress-Archive -Path "$target/*" -DestinationPath out/OneManShow-win-x64.zip -Force
node website/build.mjs
Check-Exit
if ($Installer) {
    & "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe" .\setup.iss
    Check-Exit
}
