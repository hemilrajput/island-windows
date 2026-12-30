<#
.SYNOPSIS
Installs or upgrades Island for the current user, or goes back to the previous version.
.DESCRIPTION
Run it from the extracted package. No administrator rights. Settings are kept. It does not turn on
sign-in startup or connect any tool; both are choices in Island's settings.
.PARAMETER Rollback
Swaps the installed version with the one before it.
#>
param(
    [switch]$Rollback,
    [string]$Destination = "$env:LOCALAPPDATA\Programs\Island",
    [string]$StartMenu = [Environment]::GetFolderPath('Programs')
)

$ErrorActionPreference = 'Stop'
$app = Join-Path $Destination 'app'
$previous = Join-Path $Destination 'previous'
$incoming = Join-Path $Destination 'incoming'
$running = Get-Process Island.Desktop -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$Destination\*" }
if ($running) { throw 'Exit Island first, using its icon near the clock.' }

if ($Rollback) {
    if (-not (Test-Path "$previous\Island.Desktop.exe")) { throw 'There is no previous version to go back to.' }
    if (Test-Path $incoming) { Remove-Item $incoming -Recurse }
    Move-Item $app $incoming
    try { Move-Item $previous $app } catch { Move-Item $incoming $app; throw }
    Move-Item $incoming $previous
} else {
    $source = Join-Path $PSScriptRoot 'app'
    if (-not (Test-Path "$source\Island.Desktop.exe")) { throw 'Run this from the extracted Island package.' }
    New-Item -ItemType Directory -Force $Destination | Out-Null
    if (Test-Path $incoming) { Remove-Item $incoming -Recurse }
    Copy-Item $source $incoming -Recurse # Complete copy first, so a failure leaves the old version working.
    if (Test-Path $app) {
        if (Test-Path $previous) { Remove-Item $previous -Recurse }
        Move-Item $app $previous
    }
    try { Move-Item $incoming $app } catch { if (Test-Path $previous) { Move-Item $previous $app }; throw }
    Copy-Item "$PSScriptRoot\install.ps1", "$PSScriptRoot\uninstall.ps1" $Destination -Force
}

$link = (New-Object -ComObject WScript.Shell).CreateShortcut((Join-Path $StartMenu 'Island.lnk'))
$link.TargetPath = "$app\Island.Desktop.exe"
$link.WorkingDirectory = $app
$link.Save()
Write-Output "Island $(Get-Content "$app\version.txt") is installed. Start it from the Start menu."
