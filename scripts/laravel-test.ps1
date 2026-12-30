# Runs "php artisan test" in the current folder and reports the result to Island.
param(
    [Parameter(Mandatory)][string]$Project,
    [Parameter(ValueFromRemainingArguments)][string[]]$TestArguments = @()
)
$command = @('php', 'artisan', 'test') + $TestArguments
& "$PSScriptRoot\island-run.ps1" -Project $Project -Activity test -Command $command
exit $LASTEXITCODE
