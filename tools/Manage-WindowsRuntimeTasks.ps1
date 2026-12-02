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
$definitions = [ordered]@{
    'AI Burger Clock Quit' = @{ Execute = $exe; Arguments = '--quit-running' }
    'AI Burger Clock Run' = @{ Execute = $exe; Arguments = '--autostart' }
    'AI Burger Clock Smoke' = @{ Execute = $msiPowerShell; Arguments = ('-NoLogo -NoProfile -NonInteractive -File "{0}"' -f $smokeScript) }
    'AI Burger Clock Deploy' = @{ Execute = $msiPowerShell; Arguments = ('-NoLogo -NoProfile -NonInteractive -File "{0}"' -f $deployScript) }
}

if ($WhatIfPreference) {
    foreach ($name in $definitions.Keys) {
        $definition = $definitions[$name]
        $null = $PSCmdlet.ShouldProcess($name, "$Operation interactive limited task: $($definition.Execute) $($definition.Arguments)")
    }
    return
}

if ($Operation -eq 'Register') {
    & {
        . (Join-Path $PSScriptRoot 'WindowsInteractiveTask.ps1')
        Assert-InteractiveRepository $repo
    }
}

$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
try { $userId = $identity.User.Value; $userName = $identity.Name }
finally { $identity.Dispose() }
$existing = @{}
foreach ($task in (Get-ScheduledTask -TaskPath $taskPath | Where-Object { $_.TaskName -in $definitions.Keys })) {
    $name = $task.TaskName
    $definition = $definitions[$name]
    if ($task.Principal.UserId -notin $userId, $userName -or
        $task.Principal.LogonType -ne 'Interactive' -or $task.Principal.RunLevel -ne 'Limited' -or
        @($task.Triggers | Where-Object { $_ }).Count -ne 0 -or $task.Actions.Count -ne 1 -or
        $task.Actions[0].Execute -ne $definition.Execute -or $task.Actions[0].Arguments -ne $definition.Arguments) {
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
    $principal = New-ScheduledTaskPrincipal -UserId $userId -LogonType Interactive -RunLevel Limited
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
