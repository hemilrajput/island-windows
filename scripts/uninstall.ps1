<#
.SYNOPSIS
Removes Island for the current user.
.DESCRIPTION
Removes the program, its Start menu shortcut, its own sign-in entry and its Claude Code hooks. Settings are
kept unless -RemoveSettings is given, which also deletes reminders, pinned clips, the calendar link and the music
players' sign-in and ad blocker. If Claude Code uses another settings folder, set CLAUDE_CONFIG_DIR first.
#>
param(
    [switch]$RemoveSettings,
    [string]$Destination = "$env:LOCALAPPDATA\Programs\Island",
    [string]$StartMenu = [Environment]::GetFolderPath('Programs'),
    [string]$RunKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run',
    [string]$Settings = "$env:LOCALAPPDATA\Island"
)

$ErrorActionPreference = 'Stop'
$app = Join-Path $Destination 'app'
if (-not (Test-Path "$app\Island.Desktop.exe")) { throw "Island is not installed in $Destination." }
$running = Get-Process Island.Desktop -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$Destination\*" }
if ($running) { throw 'Exit Island first, using its icon near the clock.' }

# Hooks that point to a removed program would fail in every Claude Code session.
& "$app\island.exe" claude --disconnect
if ($LASTEXITCODE) { throw 'Island could not remove its Claude Code hooks, so nothing was uninstalled.' }

$entry = (Get-ItemProperty $RunKey -ErrorAction SilentlyContinue).Island
if ($entry -eq "`"$app\Island.Desktop.exe`"") { Remove-ItemProperty $RunKey Island }
$shortcut = Join-Path $StartMenu 'Island.lnk'
if ((Test-Path $shortcut) -and (New-Object -ComObject WScript.Shell).CreateShortcut($shortcut).TargetPath -like "$Destination\*") { Remove-Item $shortcut }
foreach ($part in 'app', 'previous', 'incoming', 'install.ps1', 'uninstall.ps1') {
    $path = Join-Path $Destination $part
    if (Test-Path $path) { Remove-Item $path -Recurse }
}
if (-not (Get-ChildItem $Destination -Force)) { Remove-Item $Destination }
if ($RemoveSettings) {
    foreach ($part in 'settings.json', 'settings.previous.json', 'reminders.bin', 'notes.bin', 'clips.bin', 'calendar.bin', 'player', 'blocker') {
        if (Test-Path "$Settings\$part") { Remove-Item "$Settings\$part" -Recurse }
    }
}
Write-Output 'Island was removed.'
