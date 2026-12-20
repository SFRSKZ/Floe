# Floe Keys starts with Windows: a shortcut in the user's Startup folder to the Release build.
# Run once after `dotnet build -c Release`. Remove with: install-startup.ps1 -Remove
param([switch]$Remove)

$exe = Join-Path $PSScriptRoot 'bin\Release\net8.0-windows\FloeKeys.exe'
$link = Join-Path ([Environment]::GetFolderPath('Startup')) 'Floe Keys.lnk'

if ($Remove) {
    Remove-Item $link -ErrorAction SilentlyContinue
    Write-Host "removed $link"
    return
}

if (-not (Test-Path $exe)) { throw "build first: $exe is missing" }
$shell = New-Object -ComObject WScript.Shell
$s = $shell.CreateShortcut($link)
$s.TargetPath = $exe
$s.WorkingDirectory = Split-Path $exe
$s.Description = 'Floe Keys: Floe visualizer on the keyboard'
$s.Save()
Write-Host "startup shortcut: $link -> $exe"
Get-Item $link | Select-Object FullName, Length, LastWriteTime
