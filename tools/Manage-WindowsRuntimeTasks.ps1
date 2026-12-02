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
$definitions = [ordered]@{
    'AI Burger Clock Quit' = '--quit-running'
    'AI Burger Clock Run' = '--autostart'
}

if ($WhatIfPreference) {
    foreach ($name in $definitions.Keys) {
        $null = $PSCmdlet.ShouldProcess($name, "$Operation interactive limited task: $exe $($definitions[$name])")
    }
    return
}

$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
try { $userId = $identity.User.Value; $userName = $identity.Name }
finally { $identity.Dispose() }
$existing = @{}
foreach ($task in (Get-ScheduledTask -TaskPath $taskPath | Where-Object { $_.TaskName -in $definitions.Keys })) {
    $name = $task.TaskName
    if ($task.Principal.UserId -notin $userId, $userName -or
        $task.Principal.LogonType -ne 'Interactive' -or $task.Principal.RunLevel -ne 'Limited' -or
        @($task.Triggers | Where-Object { $_ }).Count -ne 0 -or $task.Actions.Count -ne 1 -or
        $task.Actions[0].Execute -ne $exe -or $task.Actions[0].Arguments -ne $definitions[$name]) {
        throw "Unexpected existing task: $name"
    }
    if ($Operation -eq 'Unregister' -and $task.State -eq 'Running') {
        throw "Task still running: $name"
    }
    $existing[$name] = $task
}

if ($Operation -eq 'Register') {
    if (!(Test-Path -LiteralPath $exe -PathType Leaf)) { throw 'The deployed EXE is missing.' }
    # Interactive uses the current user's interactive token, equivalent to schtasks /IT.
    $principal = New-ScheduledTaskPrincipal -UserId $userId -LogonType Interactive -RunLevel Limited
    $settings = New-ScheduledTaskSettingsSet -MultipleInstances IgnoreNew -DisallowHardTerminate -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit ([TimeSpan]::Zero)
    foreach ($name in $definitions.Keys) {
        if ($existing.ContainsKey($name) -or !$PSCmdlet.ShouldProcess($name, 'Register interactive task')) { continue }
        $action = New-ScheduledTaskAction -Execute $exe -Argument $definitions[$name] -WorkingDirectory (Split-Path -Parent $exe)
        Register-ScheduledTask -TaskName $name -TaskPath $taskPath -Action $action -Principal $principal -Settings $settings | Out-Null
    }
} else {
    foreach ($name in $definitions.Keys) {
        if (!$existing.ContainsKey($name) -or !$PSCmdlet.ShouldProcess($name, 'Unregister interactive task')) { continue }
        Unregister-ScheduledTask -TaskName $name -TaskPath $taskPath -Confirm:$false
    }
}
