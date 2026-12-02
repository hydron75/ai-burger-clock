#requires -Version 7.0
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'WindowsInteractiveTask.ps1')

exit (Invoke-InteractiveTaskRequest 'smoke' @('SourceCommit', 'SourceDirectory', 'ExeSha256') {
    param($request, $repository, $artifacts, $log)
    if ($request.SourceCommit -cnotmatch '^[0-9a-f]{40}$' -or $request.ExeSha256 -notmatch '^[0-9a-f]{64}$') {
        Stop-WD 'InvalidSmokeIdentity'
    }
    $source = Resolve-InteractiveArtifact $artifacts $request.SourceDirectory
    $exe = Join-Path $source 'AI Burger Clock.exe'
    if ((Get-WDHash $exe) -ne $request.ExeSha256) { Stop-WD 'ExeIdentityMismatch' }
    $group = 'interactive-' + $request.RequestId
    $arguments = @{
        Slot = 'after'; SourceDirectory = $source; SourceCommit = $request.SourceCommit
        ReportGroup = $group; Repeat = 1; NoForceStop = $true
    }
    & (Join-Path $repository 'test-windows.ps1') @arguments *> $log
    [ordered]@{ ExitCode = 0; ReportGroup = $group; SourceCommit = $request.SourceCommit }
})
