# Runs "npm run build" in the current folder and reports the result to Island.
param([Parameter(Mandatory)][string]$Project)
& "$PSScriptRoot\island-run.ps1" -Project $Project -Activity build -Command @('npm', 'run', 'build')
exit $LASTEXITCODE
