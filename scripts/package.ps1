<#
.SYNOPSIS
Builds an unsigned Island package for a private pilot.
.DESCRIPTION
Writes Island-<version>-win-x64.zip and its SHA-256 to -Output. Needs the .NET 10 Desktop Runtime on
the target PC unless -SelfContained is used, which makes the package much larger.
#>
param([string]$Output = "$PSScriptRoot\..\artifacts", [switch]$SelfContained)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$version = ([xml](Get-Content "$root\Directory.Build.props")).Project.PropertyGroup.Version
$folder = New-Item -ItemType Directory -Force $Output
$name = "Island-$version-win-x64"
$stage = Join-Path $folder.FullName $name
if (Test-Path $stage) { throw "Remove $stage first." }
foreach ($project in 'Island.Desktop', 'Island.Cli') {
    # A separate build folder, so a running development copy is never locked or replaced.
    dotnet publish "$root\src\$project" -c Release -r win-x64 --self-contained $SelfContained.IsPresent.ToString().ToLower() `
        --artifacts-path (Join-Path $folder.FullName 'build') -p:DebugType=none -o "$stage\app" -v q
    if ($LASTEXITCODE) { throw "$project did not build." }
}
Set-Content "$stage\app\version.txt" $version
Copy-Item "$PSScriptRoot\island-run.ps1" "$stage\app"
Copy-Item "$PSScriptRoot\install.ps1", "$PSScriptRoot\uninstall.ps1" $stage
$zip = "$stage.zip"
Compress-Archive "$stage\*" $zip -Force
"$((Get-FileHash $zip).Hash.ToLower())  $name.zip" | Set-Content "$zip.sha256"
Remove-Item $stage -Recurse
Write-Output $zip
