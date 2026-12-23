#requires -Version 7.0
$ErrorActionPreference = 'Stop'
if (!(Test-Path Function:\Assert-InteractiveRepository)) { throw 'DEPLOY:TaskRegistrationRequired' }
. (Join-Path $PSScriptRoot 'WindowsInteractiveTask.ps1')

exit (Invoke-InteractiveTaskRequest 'smoke' @('SourceCommit', 'SourceDirectory', 'ExeSha256', 'PayloadSha256') {
    param($request, $repository, $artifacts, $log)
    if ($request.SourceCommit -cnotmatch '^[0-9a-f]{40}$' -or $request.ExeSha256 -notmatch '^[0-9a-f]{64}$' -or
        $request.PayloadSha256 -notmatch '^[0-9a-f]{64}$') {
        Stop-WD 'InvalidSmokeIdentity'
    }
    $source = Resolve-InteractiveArtifact $artifacts $request.SourceDirectory
    $exe = Join-Path $source 'AI Burger Clock.exe'
    if ((Get-WDHash $exe) -ne $request.ExeSha256) { Stop-WD 'ExeIdentityMismatch' }
    $group = 'is-' + $request.RequestId.Substring(0, 8)
    $groupPath = Assert-WDChildPath (Join-Path $artifacts $group) $artifacts
    if (Test-Path -LiteralPath $groupPath) { Stop-WD 'SmokeReportGroupExists' }
    $arguments = @{
        Slot = 'after'; SourceDirectory = $source; SourceCommit = $request.SourceCommit
        ExpectedExeSha256 = $request.ExeSha256; ExpectedPayloadSha256 = $request.PayloadSha256
        ReportGroup = $group; NoForceStop = $true
    }
    & (Join-Path $repository 'test-windows.ps1') @arguments *> $log
    [ordered]@{ ExitCode = 0; ReportGroup = $group; SourceCommit = $request.SourceCommit; PayloadSha256 = $request.PayloadSha256 }
})
