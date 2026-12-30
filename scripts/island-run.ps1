<#
.SYNOPSIS
Runs a build or test command and reports its status to Island.
.DESCRIPTION
The command's output and exit code are never changed. If Island or its command-line tool is
missing, the command simply runs.
.EXAMPLE
.\island-run.ps1 -Project web -Activity build npm run build
#>
param(
    [Parameter(Mandatory)][ValidatePattern('^[a-zA-Z0-9_-]{1,32}$')][string]$Project,
    [Parameter(Mandatory)][ValidateSet('build', 'test')][string]$Activity,
    [Parameter(Mandatory, ValueFromRemainingArguments)][string[]]$Command
)

$reporter = Get-Command island -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
if (-not $reporter) {
    # The package keeps this script beside the command, which is not on the PATH.
    $reporter = Get-Command "$PSScriptRoot\island.exe" -CommandType Application -ErrorAction SilentlyContinue
}
$run = [guid]::NewGuid().ToString()

function Send-IslandStatus([int]$Sequence, [string[]]$Status) {
    if (-not $reporter) { return }
    try {
        & $reporter.Source report --run $run --sequence $Sequence --project $Project --activity $Activity @Status 2>$null | Out-Null
    } catch { }
}

$program = $Command[0]
$arguments = @($Command | Select-Object -Skip 1)
$exitCode = $null
Send-IslandStatus 1 @('--state', 'running')
try {
    $global:LASTEXITCODE = $null
    & $program @arguments
    $succeeded = $?
    # Scripts and cmdlets may not set an exit code.
    $exitCode = if ($null -ne $global:LASTEXITCODE) { $global:LASTEXITCODE } elseif ($succeeded) { 0 } else { 1 }
} catch {
    Write-Error $_ -ErrorAction Continue
    $exitCode = 1
} finally {
    # Still null when the user pressed Ctrl+C.
    if ($null -eq $exitCode) { Send-IslandStatus 2 @('--state', 'cancelled') }
}
$state = if ($exitCode -eq 0) { 'succeeded' } else { 'failed' }
Send-IslandStatus 2 @('--state', $state, '--exit-code', "$exitCode")
exit $exitCode
