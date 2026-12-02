#requires -Version 7.0
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'WindowsInteractiveTask.ps1')

exit (Invoke-InteractiveTaskRequest 'deploy' @('ReceiptPath') {
    param($request, $repository, $artifacts, $log)
    $receiptPath = Resolve-InteractiveArtifact $artifacts $request.ReceiptPath
    $receipt = Read-WDReceipt $repository $receiptPath
    $deployment = Invoke-WindowsDeployment -Repository $repository -ReceiptPath $receiptPath -ThroughRuntimeTask
    $deployment | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $log -Encoding utf8
    $runtime = $null
    if ($deployment.Succeeded) {
        $exe = Join-Path $repository 'dist\win-x64\AI Burger Clock.exe'
        $session = (Get-Process -Id $PID).SessionId
        $elapsed = [Diagnostics.Stopwatch]::StartNew()
        do {
            $processes = @(Get-WDAppProcesses)
            if ($processes.Count -eq 1 -and $processes[0].SessionId -eq $session -and $processes[0].Path -eq $exe) {
                Assert-WDExe $exe $receipt.Candidate
                $runtime = [ordered]@{ ProcessId = $processes[0].Id; SessionId = $session; FileVersion = $receipt.Candidate.FileVersion; SHA256 = $receipt.Candidate.SHA256 }
                break
            }
            Start-Sleep -Milliseconds 200
        } while ($elapsed.Elapsed.TotalSeconds -lt 10)
    }
    [ordered]@{
        ExitCode = if ($null -ne $runtime) { 0 } else { 1 }
        Failure = if (!$deployment.Succeeded) { $deployment.Failure } elseif ($null -eq $runtime) { 'RuntimeUnconfirmed' } else { $null }
        Deployment = $deployment
        Runtime = $runtime
    }
})
