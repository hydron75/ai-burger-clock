#requires -Version 7.0
# Synthetic entry points only. No task registration, scheduler, real payload or app.
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$script:checks = 0
function Assert-Test([bool]$Condition, [string]$Message) {
    if (!$Condition) { throw "FAIL: $Message" }
    $script:checks++
}

function Test-LaunchLogFailure([string]$Root) {
    # Invoke only the task's work block, substituting every deployment boundary.
    $ast = (Get-Command (Join-Path $PSScriptRoot 'Invoke-WindowsDeployTask.ps1')).ScriptBlock.Ast
    $call = $ast.Find({param($n) $n -is [Management.Automation.Language.CommandAst] -and
        $n.GetCommandName() -eq 'Invoke-InteractiveTaskRequest'}, $true)
    $work = $call.CommandElements[-1].ScriptBlock.GetScriptBlock()
    $log = Join-Path $Root 'locked.log'
    $lock = [IO.File]::Open($log, 'CreateNew', 'Write', 'None')
    $expected = Join-Path $Root 'dist\win-x64\AI Burger Clock.exe'
    function Resolve-InteractiveArtifact { 'synthetic' }
    function Invoke-WindowsDeployment {
        param($Repository, $ReceiptPath, [switch]$ThroughRuntimeTask)
        Assert-Test $ThroughRuntimeTask.IsPresent 'Deploy requests the registered Run task'
        @{ Succeeded = $true; AppLaunchRequested = $true; FileVersion = '1.0.0.0'; SHA256 = 'a' * 64
            ProductVersion = '1.0.0+' + ('b' * 40); SourceCommit = 'b' * 40 }
    }
    function Get-WDAppProcesses { @{ Id = 12345; Path = $expected; SessionId = (Get-Process -Id $PID).SessionId } }
    function Assert-WDExe {
        Assert-Test ($args[0] -eq $expected -and $args[1].ProductVersion -eq ('1.0.0+' + ('b' * 40))) 'runtime verification still runs with the verified identity'
        if ($mismatch) { throw 'DEPLOY:ExeIdentityMismatch' }
    }
    try {
        $mismatch = $false
        $result = & $work @{ ReceiptPath = 'synthetic' } $Root $Root $log
        $mismatch = $true
        $failed = & $work @{ ReceiptPath = 'synthetic' } $Root $Root $log
    }
    finally { $lock.Dispose() }
    Assert-Test ($result.Deployment.AppLaunchRequested -and $result.Runtime.ProcessId -eq 12345) 'launch and runtime retained'
    Assert-Test ($result.LogFailure -eq 'RunnerLogWriteFailed') 'locked runner log is visible in details'
    Assert-Test ($failed.ExitCode -eq 1 -and $failed.Failure -eq 'ExeIdentityMismatch' -and !$failed.Runtime) 'runtime mismatch still fails'
    Assert-Test ($failed.Deployment.AppLaunchRequested -and $failed.LogFailure -eq 'RunnerLogWriteFailed') 'both outcomes survive a mismatch'
}

function Test-EntryGuard([string]$Root) {
    $tools = Join-Path $Root 'tools'
    [void][IO.Directory]::CreateDirectory($tools)
    $manage = Join-Path $tools 'Manage-WindowsRuntimeTasks.ps1'
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Manage-WindowsRuntimeTasks.ps1') -Destination $manage
    $marker = Join-Path $Root 'entered'
    foreach ($name in 'Smoke','Deploy') {
        Set-Content -LiteralPath (Join-Path $tools "Invoke-Windows${name}Task.ps1") -Value @'
[IO.File]::WriteAllText((Join-Path $PSScriptRoot "../entered"), "fixture")
if (!(Test-Path Function:\Assert-InteractiveRepository)) { exit 2 }
Assert-InteractiveRepository (Split-Path -Parent $PSScriptRoot)
exit 0
'@
    }
    $gitArgs = @('-C', $Root, '-c', "safe.directory=$Root", '-c', "core.hooksPath=$Root/.git/no-hooks")
    git @gitArgs init -q -b main
    if ($LASTEXITCODE) { throw 'fixture init failed' }
    git @gitArgs add tools
    if ($LASTEXITCODE) { throw 'fixture add failed' }
    git @gitArgs -c user.name="Claude" -c user.email="noreply@anthropic.com" -c commit.gpgSign=false commit -qm 'Synthetic task guards'
    if ($LASTEXITCODE) { throw 'fixture commit failed' }
    $actions = & { . $manage -Operation Register -WhatIf; $definitions }
    foreach ($name in 'Smoke','Deploy') {
        $action = $actions["AI Burger Clock $name"]
        $entry = Join-Path $tools "Invoke-Windows${name}Task.ps1"
        $clean = [IO.File]::ReadAllBytes($entry)
        foreach ($mode in 'Dirty','Untracked','OtherBranch','Clean') {
            $extra = Join-Path $tools 'extra.ps1'
            if ($mode -eq 'Dirty') { Add-Content -LiteralPath $entry -Value '# uncommitted' }
            if ($mode -eq 'Untracked') { [IO.File]::WriteAllText($extra, '# synthetic') }
            if ($mode -eq 'OtherBranch') {
                git @gitArgs branch -m other
                if ($LASTEXITCODE) { throw 'fixture branch failed' }
            }
            $process = Start-Process -FilePath $action.Execute -ArgumentList $action.Arguments -WindowStyle Hidden -Wait -PassThru
            $allowed = $mode -eq 'Clean'
            Assert-Test (($process.ExitCode -eq 0) -eq $allowed) "$name $mode gate exit code"
            Assert-Test ((Test-Path -LiteralPath $marker) -eq $allowed) "$name $mode loads only a clean entry point"
            if ($allowed) { Remove-Item -LiteralPath $marker }
            else {
                $result = Get-Content -LiteralPath (Join-Path $Root "artifacts/windows-interactive/$name/result.json") -Raw | ConvertFrom-Json
                $reason = if ($mode -eq 'OtherBranch') { 'RepositoryNotOnMain' } else { 'RepositoryNotClean' }
                Assert-Test ($result.ExitCode -eq 1 -and $result.Failure -eq $reason) "$name $mode guard failure recorded"
            }
            if ($mode -eq 'Dirty') { [IO.File]::WriteAllBytes($entry, $clean) }
            if ($mode -eq 'Untracked') { Remove-Item -LiteralPath $extra }
            if ($mode -eq 'OtherBranch') {
                git @gitArgs branch -m main
                if ($LASTEXITCODE) { throw 'fixture restore failed' }
            }
        }
    }
}

$root = Join-Path (Split-Path -Parent $PSScriptRoot) ('artifacts/test-interactive/' + [guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($root)
Test-LaunchLogFailure $root
Test-EntryGuard (Join-Path $root "app's copy")
Write-Output "PASS interactive task guards: $script:checks"
