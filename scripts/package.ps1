<#
.SYNOPSIS
Builds Island's setup file.
.DESCRIPTION
Writes Island-Setup-<version>.exe and its SHA-256 to -Output. The setup contains .NET, so the other PC needs
nothing else. It is not signed. Needs Inno Setup 7: winget install JRSoftware.InnoSetup
.PARAMETER Define
Replaces names in setup.iss, for example 'Id=IslandTest', to try a setup next to a real installation.
#>
param([string]$Output = "$PSScriptRoot\..\artifacts", [string]$Compiler, [string[]]$Define = @())

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$version = ([xml](Get-Content "$root\Directory.Build.props")).Project.PropertyGroup.Version
$folder = (New-Item -ItemType Directory -Force $Output).FullName
if (-not $Compiler) {
    $Compiler = @(
        "$root\artifacts\tools\inno\ISCC.exe", "$env:LOCALAPPDATA\Programs\Inno Setup 7\ISCC.exe", "$env:ProgramFiles\Inno Setup 7\ISCC.exe"
        (Get-Command iscc -ErrorAction SilentlyContinue).Source
    ) | Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1
}
if (-not $Compiler) { throw 'Inno Setup 7 is missing. Install it with: winget install JRSoftware.InnoSetup' }

$stage = Join-Path $folder 'stage'
if (Test-Path $stage) { Remove-Item $stage -Recurse }
# The app comes last: both bring .NET along, and only its copy has the complete WindowsBase.dll.
foreach ($project in 'Island.Cli', 'Island.Desktop') {
    # A separate build folder, so a running development copy is never locked or replaced.
    dotnet publish "$root\src\$project" -c Release -r win-x64 --self-contained true --artifacts-path (Join-Path $folder 'build') `
        -p:PublishReadyToRun=true -p:DebugType=none -p:SatelliteResourceLanguages=en -o $stage -v q
    if ($LASTEXITCODE) { throw "$project did not build." }
}
Copy-Item "$PSScriptRoot\island-run.ps1", "$root\LICENSE", "$root\THIRD-PARTY-NOTICES.md" $stage
$dotnet = Split-Path (Get-Command dotnet).Source
foreach ($name in 'LICENSE.txt', 'ThirdPartyNotices.txt') { Copy-Item "$dotnet\$name" "$stage\dotnet-$name" }

$id = @($Define -match '^Id=' -replace '^Id=')[0]
$setup = Join-Path $folder "$(if ($id) { $id } else { 'Island' })-Setup-$version.exe"
& $Compiler /Qp "/DVersion=$version" "/DSource=$stage" "/DOutput=$folder" @($Define | ForEach-Object { "/D$_" }) "$PSScriptRoot\setup.iss"
if ($LASTEXITCODE) { throw 'The setup was not built.' }
Remove-Item $stage -Recurse
"$((Get-FileHash $setup).Hash.ToLower())  $(Split-Path $setup -Leaf)" | Set-Content "$setup.sha256"
Write-Output $setup
