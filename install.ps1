# Builds the app, installs it for the current user, sets it to start with Windows, and starts it.
# Needs the .NET 10 SDK. Run:  powershell -ExecutionPolicy Bypass -File install.ps1
# Add -NoAutoStart to skip the start-with-Windows entry (you can also toggle it in the tray menu).
param([switch]$NoAutoStart)
$ErrorActionPreference = 'Stop'

$name = 'win-util-wallpaper'
$dest = Join-Path $env:LOCALAPPDATA "Programs\$name"
$exe = Join-Path $dest "$name.exe"

# Stop a running copy from this install folder so its files can be replaced.
Get-Process $name -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe } | Stop-Process

dotnet publish (Join-Path $PSScriptRoot 'src\WinUtilWallpaper') -c Release -o $dest --nologo -v q
if ($LASTEXITCODE -ne 0) { throw "Build failed." }

if (-not $NoAutoStart) {
    Set-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name $name -Value "`"$exe`""
}
Start-Process $exe
"Installed to $dest and started. Look for the two-monitor icon in the tray (it may be under the ^ arrow)."
