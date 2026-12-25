#requires -Version 7.0
$ErrorActionPreference = 'Stop'
if (!(Test-Path Function:\Assert-InteractiveRepository)) { throw 'DEPLOY:TaskRegistrationRequired' }
. (Join-Path $PSScriptRoot 'WindowsInteractiveTask.ps1')

exit (Invoke-InteractiveTaskRequest 'deploy' @('ReceiptPath') {
    param($request, $repository, $artifacts, $log)
    $receiptPath = Resolve-InteractiveArtifact $artifacts $request.ReceiptPath
    $deployment = Invoke-WindowsDeployment -Repository $repository -ReceiptPath $receiptPath -ThroughRuntimeTask
    # Run may already be in flight. A locked log must not skip verification or lose the receipt outcome.
    $logFailure = $null
    try { $deployment | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $log -Encoding utf8 -ErrorAction Stop }
    catch { $logFailure = 'RunnerLogWriteFailed' }
    $runtime = $null
    $runtimeFailure = 'RuntimeUnconfirmed'
    if ($deployment.Succeeded) {
        try {
            $exe = Join-Path $repository 'dist\win-x64\AI Burger Clock.exe'
            $session = (Get-Process -Id $PID).SessionId
            $elapsed = [Diagnostics.Stopwatch]::StartNew()
            do {
                $processes = @(Get-WDAppProcesses)
                if ($processes.Count -eq 1 -and $processes[0].SessionId -eq $session -and $processes[0].Path -eq $exe) {
                    Assert-WDExe $exe $deployment
                    $runtime = [ordered]@{
                        ProcessId = $processes[0].Id; SessionId = $session
                        FileVersion = $deployment.FileVersion; ProductVersion = $deployment.ProductVersion
                        SourceCommit = $deployment.SourceCommit; SHA256 = $deployment.SHA256
                    }
                    break
                }
                Start-Sleep -Milliseconds 200
            } while ($elapsed.Elapsed.TotalSeconds -lt 10)
        } catch {
            if ($_.Exception.Message -cmatch '^DEPLOY:([A-Za-z]+)$') { $runtimeFailure = $Matches[1] }
        }
    }
    [ordered]@{
        ExitCode = if ($null -ne $runtime) { 0 } else { 1 }
        Failure = if (!$deployment.Succeeded) { $deployment.Failure } elseif ($null -eq $runtime) { $runtimeFailure } else { $null }
        Deployment = $deployment
        LogFailure = $logFailure
        Runtime = $runtime
    }
})
