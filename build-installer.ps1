# Локальная сборка установщика и пакета обновления (то же, что делает GitHub Actions).
# Запуск: powershell -ExecutionPolicy Bypass -File build-installer.ps1 -Version 3.0.0 [-Repo owner/repo]
param([string]$Version = "3.0.0", [string]$Repo = "")
$ErrorActionPreference = "Stop"
Remove-Item out -Recurse -Force -ErrorAction SilentlyContinue
dotnet publish NovaOS.csproj -c Release -r win-x64 --self-contained true -p:Version=$Version -p:NovaUpdateRepo=$Repo -o out/app
dotnet run --project Tools/NovaPack/NovaPack.csproj -c Release -- pack out/app "out/NovaOS-$Version.novapkg" --version $Version --notes "Локальная сборка $Version"
dotnet run --project Tools/NovaPack/NovaPack.csproj -c Release -- zip out/app Installer/NovaSetup/payload.zip
dotnet publish Installer/NovaSetup/NovaSetup.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:Version=$Version -o out/setup
Move-Item out/setup/NovaSetup.exe "out/NovaOS-Setup-$Version.exe" -Force
Write-Host "`nГотово: out\NovaOS-Setup-$Version.exe и out\NovaOS-$Version.novapkg" -ForegroundColor Cyan
