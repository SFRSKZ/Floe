# Builds Floe One and wraps it in a single setup exe that installs it for the current user.
# Run the setup from Explorer: started from inside a packaged app, it would land in that app's private AppData.
param(
    [string]$Configuration = "Release",
    [string]$Out = (Join-Path (Split-Path -Parent $PSScriptRoot) "work"))

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$stage = Join-Path ([IO.Path]::GetTempPath()) "floe-setup-stage-one"
$app = Join-Path $stage "app"
$zip = Join-Path $stage "Floe.zip"

New-Item -ItemType Directory $Out -Force | Out-Null
if (Test-Path $stage) { Remove-Item -Recurse -Force $stage }
New-Item -ItemType Directory $app | Out-Null

# self-contained: the .NET 8 desktop runtime travels with Floe One, so a fresh PC needs nothing installed first.
# publish has no --no-incremental of its own (only build does), so force a full build and publish that output
dotnet build (Join-Path $root "src\Floe.App\Floe.App.csproj") -c $Configuration -r win-x64 --self-contained true -v q -nologo --no-incremental
if ($LASTEXITCODE -ne 0) { throw "Floe One build failed" }
dotnet publish (Join-Path $root "src\Floe.App\Floe.App.csproj") -c $Configuration -r win-x64 --self-contained true -o $app -v q -nologo
if ($LASTEXITCODE -ne 0) { throw "Floe One publish failed" }
Compress-Archive -Path (Join-Path $app "*") -DestinationPath $zip

dotnet publish (Join-Path $PSScriptRoot "FloeSetup\FloeSetup.csproj") -c Release "-p:FloePayload=$zip" -o (Join-Path $stage "setup") -v q -nologo
if ($LASTEXITCODE -ne 0) { throw "Floe One setup build failed" }
Copy-Item (Join-Path $stage "setup\FloeOneSetup.exe") (Join-Path $Out "FloeOneSetup.exe") -Force
"Setup: $(Join-Path $Out "FloeOneSetup.exe")"
