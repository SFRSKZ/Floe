# Builds Floe One into its fixed install folder and restarts it there.
# Autostart points at whichever exe ran last, so the dock always runs from this one place.
param([string]$Configuration = "Release")

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$install = Join-Path $env:LOCALAPPDATA "FloeOne\app"

# Floe and FloeCP77 are the two docks Floe One replaced; MacDock is the name before those.
Get-Process FloeOne, Floe, FloeCP77, MacDock -ErrorAction SilentlyContinue | ForEach-Object {
    $_.CloseMainWindow() | Out-Null
    if (-not $_.WaitForExit(3000)) { Stop-Process -Id $_.Id -Force }
}

# shaders the dock would otherwise compile on its UI thread (seconds of freeze each)
python (Join-Path $root "tools\compile-shaders.py") | Select-String -Pattern "WARNING|shaders"
if ($LASTEXITCODE -ne 0) { throw "shader prebuild failed" }

# self-contained like the setup installs it: a framework-dependent build here leaves the app-local .NET host
# looking for Microsoft.NETCore.App next to FloeOne.exe, and the dock never starts
dotnet build (Join-Path $root "src\Floe.App\Floe.App.csproj") -c $Configuration -r win-x64 --self-contained true "-p:OutDir=$install\" | Select-String -Pattern " error |Hata|Uyarı|Warn"
if ($LASTEXITCODE -ne 0) { throw "build failed" }

# through the shell, not as our own child: started from inside another app (Claude, an editor) the dock would be
# closed along with that app when it updates or quits
Start-Process explorer.exe ("`"" + (Join-Path $install "FloeOne.exe") + "`"")
"Floe One running from $install"
