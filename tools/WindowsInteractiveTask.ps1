# Functions shared by the two fixed interactive task entry points.
. (Join-Path $PSScriptRoot 'WindowsDeployment.ps1')

function Resolve-InteractiveArtifact([string]$Root, [string]$RelativePath) {
    if ([string]::IsNullOrWhiteSpace($RelativePath) -or [IO.Path]::IsPathRooted($RelativePath) -or $RelativePath.Contains(':')) {
        Stop-WD 'InvalidArtifactPath'
    }
    Assert-WDChildPath (Join-Path $Root $RelativePath) $Root
}

function Invoke-InteractiveTaskRequest([string]$Purpose, [string[]]$Fields, [scriptblock]$Work) {
    Assert-WDExternalContext
    if ((Get-Process -Id $PID).SessionId -eq 0) { Stop-WD 'InteractiveSessionRequired' }
    $repository = Split-Path -Parent $PSScriptRoot
    $artifacts = Join-Path $repository 'artifacts'
    $basePath = Assert-WDChildPath (Join-Path $artifacts 'windows-interactive') $artifacts
    $directory = Assert-WDChildPath (Join-Path $basePath $Purpose) $basePath
    [void][IO.Directory]::CreateDirectory($directory)

    $gate = Assert-WDChildPath (Join-Path $basePath 'operation.lock') $basePath
    $requestPath = Join-Path $directory 'request.json'
    $resultPath = Assert-WDChildPath (Join-Path $directory 'result.json') $directory
    $result = [ordered]@{ RequestId = $null; ExitCode = 1; Failure = $null; Details = $null }
    $lock = $null
    try {
        $lock = [IO.File]::Open($gate, 'OpenOrCreate', 'ReadWrite', 'None')
        Assert-InteractiveRepository $repository
        $actualPath = Get-WDActualPath $requestPath
        if ((Get-Item -LiteralPath $actualPath).Length -gt 4KB) { Stop-WD 'RequestTooLarge' }
        $request = [IO.File]::ReadAllText($actualPath) | ConvertFrom-Json -AsHashtable
        $allowed = @('RequestId') + $Fields
        if ($request -isnot [Collections.IDictionary] -or $request.Count -ne $allowed.Count) { Stop-WD 'InvalidRequest' }
        foreach ($key in $allowed) {
            if ($request[$key] -isnot [string] -or !$request[$key]) { Stop-WD 'InvalidRequest' }
        }
        if ($request.RequestId -cnotmatch '^[0-9a-f]{32}$') { Stop-WD 'InvalidRequestId' }
        $result.RequestId = $request.RequestId

        $run = Assert-WDChildPath (Join-Path $directory $request.RequestId) $directory
        if (Test-Path -LiteralPath $run) { Stop-WD 'RequestAlreadyUsed' }
        [void][IO.Directory]::CreateDirectory($run)
        $log = Join-Path $run 'runner.log'
        $result.Details = & $Work $request $repository $artifacts $log
        $result.ExitCode = [int]$result.Details.ExitCode
        if ($result.ExitCode -ne 0 -and $result.Details.Contains('Failure')) {
            $result.Failure = $result.Details.Failure
        }
    } catch {
        $msg = $_.Exception.Message
        $result.Failure = if ($msg -cmatch '^DEPLOY:[A-Za-z]+$') { $msg.Substring(7) } else { 'TaskFailed' }
    } finally {
        try {
            $temp = Assert-WDChildPath (Join-Path $directory ("result-" + [guid]::NewGuid().ToString('N') + '.tmp')) $directory
            [IO.File]::WriteAllText($temp, (ConvertTo-Json -InputObject $result -Depth 10), [Text.UTF8Encoding]::new($false))
            [IO.File]::Move($temp, $resultPath, $true)
        } finally { if ($null -ne $lock) { $lock.Dispose() } }
    }
    $result.ExitCode
}
