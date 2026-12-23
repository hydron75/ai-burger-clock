#requires -Version 5.1
[CmdletBinding(SupportsShouldProcess)]
param(
    [Parameter(Mandatory)]
    [ValidateSet('Register', 'Unregister')]
    [string]$Operation
)

$ErrorActionPreference = 'Stop'
$taskPath = '\'
$repo = Split-Path -Parent $PSScriptRoot
$exe = Join-Path $repo 'dist\win-x64\AI Burger Clock.exe'
$msiPowerShell = Join-Path ([Environment]::GetFolderPath('ProgramFiles')) 'PowerShell\7\pwsh.exe'
$smokeScript = Join-Path $PSScriptRoot 'Invoke-WindowsSmokeTask.ps1'
$deployScript = Join-Path $PSScriptRoot 'Invoke-WindowsDeployTask.ps1'

function Assert-InteractiveRepository([string]$Repository) {
    $git = Get-Command 'git.exe' -CommandType Application -ErrorAction SilentlyContinue |
        Select-Object -First 1 -ExpandProperty Path
    if (!$git -or ![IO.Path]::IsPathRooted($git) -or !(Test-Path -LiteralPath $git -PathType Leaf)) {
        throw 'DEPLOY:GitUnavailable'
    }

    $root = (Get-Item -LiteralPath $Repository).FullName
    $options = @('--no-optional-locks', '-C', $root, '-c', ('safe.directory=' + $root), '-c', 'core.fsmonitor=false')
    $PSNativeCommandUseErrorActionPreference = $false
    $topLevel = & $git @options rev-parse --show-toplevel 2>$null
    if ($LASTEXITCODE -ne 0 -or [IO.Path]::GetFullPath([string]$topLevel) -ine $root) {
        throw 'DEPLOY:RepositoryNotOnMain'
    }
    $branch = & $git @options symbolic-ref --quiet --short HEAD 2>$null
    if ($LASTEXITCODE -ne 0 -or $branch -cne 'main') { throw 'DEPLOY:RepositoryNotOnMain' }
    $changes = & $git @options status --porcelain --untracked-files=all -- tools test-windows.ps1 deploy-windows.ps1 build.ps1 2>$null
    if ($LASTEXITCODE -ne 0 -or $changes) { throw 'DEPLOY:RepositoryNotClean' }
}

# Task Scheduler stores this check with the action, outside the mutable working tree.
# No command or script path is read from a request.
function Invoke-GuardedEntry([string]$Repository, [string]$Purpose) {
    $ErrorActionPreference = 'Stop'
    try { Assert-InteractiveRepository $Repository }
    catch {
        $code = 'RepositoryCheckFailed'
        if ($_.Exception.Message -cmatch '^DEPLOY:([A-Za-z]+)$') { $code = $Matches[1] }
        $dir = Join-Path $Repository ('artifacts\windows-interactive\' + $Purpose)
        # Never load repository helpers to report a failed guard, or follow links for this write.
        $cursor = [IO.DirectoryInfo]::new($dir)
        while ($cursor) {
            if ($cursor.Exists -and ($cursor.Attributes -band [IO.FileAttributes]::ReparsePoint)) { exit 1 }
            $cursor = $cursor.Parent
        }
        [void][IO.Directory]::CreateDirectory($dir)
        $tmp = Join-Path $dir ([guid]::NewGuid().ToString('N') + '.tmp')
        $result = @{ RequestId = $null; ExitCode = 1; Failure = $code; Details = $null }
        [IO.File]::WriteAllText($tmp, ($result | ConvertTo-Json))
        [IO.File]::Move($tmp, (Join-Path $dir 'result.json'), $true)
        exit 1
    }
    & (Join-Path $Repository ('tools\Invoke-Windows' + $Purpose + 'Task.ps1'))
    exit $LASTEXITCODE
}

function Get-GuardedArguments([ValidateSet('Smoke','Deploy')][string]$Purpose) {
    $rootLiteral = $repo.Replace("'", "''")
    $check = (Get-Command Assert-InteractiveRepository -CommandType Function).ScriptBlock.ToString()
    $entry = (Get-Command Invoke-GuardedEntry -CommandType Function).ScriptBlock.ToString()
    $command = "function Assert-InteractiveRepository {$check}; & {$entry} '$rootLiteral' '$Purpose'"
    if ($command.Contains('"')) { throw 'Invalid task argument quoting' }
    '-NoLogo -NoProfile -NonInteractive -Command "' + $command.Replace([string][char]13, '') + '"'
}

$definitions = [ordered]@{
    'AI Burger Clock Quit' = @{ Execute = $exe; Arguments = '--quit-running' }
    'AI Burger Clock Run' = @{ Execute = $exe; Arguments = '--autostart' }
    'AI Burger Clock Smoke' = @{ Execute = $msiPowerShell; Arguments = Get-GuardedArguments Smoke }
    'AI Burger Clock Deploy' = @{ Execute = $msiPowerShell; Arguments = Get-GuardedArguments Deploy }
}

if ($WhatIfPreference) {
    foreach ($name in $definitions.Keys) {
        $definition = $definitions[$name]
        $null = $PSCmdlet.ShouldProcess($name, "$Operation interactive limited task: $($definition.Execute) $($definition.Arguments)")
    }
    return
}

if ($Operation -eq 'Register') { Assert-InteractiveRepository $repo }
. (Join-Path $PSScriptRoot 'WindowsDeployment.ps1')

$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
try { $userSid = $identity.User }
finally { $identity.Dispose() }
$existing = @{}
foreach ($task in (Get-ScheduledTask -TaskPath $taskPath | Where-Object { $_.TaskName -in $definitions.Keys })) {
    $name = $task.TaskName
    $definition = $definitions[$name]
    # Allow removal of the exact previous definitions during the separately approved migration.
    $allowed = @($definition.Arguments)
    if ($Operation -eq 'Unregister' -and $name -in @('AI Burger Clock Smoke', 'AI Burger Clock Deploy')) {
        $oldPath = if ($name -eq 'AI Burger Clock Smoke') { $smokeScript } else { $deployScript }
        $allowed += '-NoLogo -NoProfile -NonInteractive -File "{0}"' -f $oldPath
    }
    if (!(Test-WDTaskOwner $task.Principal.UserId $userSid) -or
        $task.Principal.LogonType -ne 'Interactive' -or $task.Principal.RunLevel -ne 'Limited' -or
        @($task.Triggers | Where-Object { $_ }).Count -ne 0 -or $task.Actions.Count -ne 1 -or
        $task.Actions[0].Execute -ne $definition.Execute -or $task.Actions[0].Arguments -cnotin $allowed) {
        throw "Unexpected existing task: $name"
    }
    if ($Operation -eq 'Unregister' -and $task.State -eq 'Running') {
        throw "Task still running: $name"
    }
    $existing[$name] = $task
}

if ($Operation -eq 'Register') {
    foreach ($path in @($exe, $msiPowerShell, $smokeScript, $deployScript)) {
        if (!(Test-Path -LiteralPath $path -PathType Leaf)) { throw 'A required task executable or script is missing.' }
    }
    # Interactive uses the current user's interactive token, equivalent to schtasks /IT.
    $principal = New-ScheduledTaskPrincipal -UserId $userSid.Value -LogonType Interactive -RunLevel Limited
    $settings = New-ScheduledTaskSettingsSet -MultipleInstances IgnoreNew -DisallowHardTerminate -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit ([TimeSpan]::Zero)
    foreach ($name in $definitions.Keys) {
        if ($existing.ContainsKey($name) -or !$PSCmdlet.ShouldProcess($name, 'Register interactive task')) { continue }
        $definition = $definitions[$name]
        $action = New-ScheduledTaskAction -Execute $definition.Execute -Argument $definition.Arguments -WorkingDirectory (Split-Path -Parent $definition.Execute)
        Register-ScheduledTask -TaskName $name -TaskPath $taskPath -Action $action -Principal $principal -Settings $settings | Out-Null
    }
} else {
    foreach ($name in $definitions.Keys) {
        if (!$existing.ContainsKey($name) -or !$PSCmdlet.ShouldProcess($name, 'Unregister interactive task')) { continue }
        Unregister-ScheduledTask -TaskName $name -TaskPath $taskPath -Confirm:$false
    }
}
