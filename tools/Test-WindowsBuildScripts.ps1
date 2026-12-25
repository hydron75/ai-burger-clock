#requires -Version 7.0
[CmdletBinding()]
param(
    [ValidateSet('All', 'BUILD-01', 'BUILD-05')][string]$Case = 'All',
    [string]$EvidenceDirectory
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
if (-not $IsWindows) { throw 'These Windows script regressions require PowerShell 7 on Windows.' }
$repository = Split-Path -Parent $PSScriptRoot
if (-not $EvidenceDirectory) { $EvidenceDirectory = Join-Path $repository 'artifacts/review-windows/build' }
[IO.Directory]::CreateDirectory($EvidenceDirectory) | Out-Null
$fixture = Join-Path $EvidenceDirectory ('fixture-' + [Guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($fixture) | Out-Null
$script:checks = 0
function Assert-True([bool]$Condition, [string]$Message) {
    if (-not $Condition) { throw "FAIL: $Message" }
    $script:checks++
    Write-Output "PASS: $Message"
}

function Invoke-BuildFixture([string]$Name, [int]$SelfTestExitCode, [bool]$Publish = $true,
    [switch]$LockDestination, [switch]$FailAfterReplace, [switch]$FailRestore) {
    $directory = Join-Path $fixture $Name
    [IO.Directory]::CreateDirectory((Join-Path $directory 'dist/win-x64')) | Out-Null
    $build = Get-Content -LiteralPath (Join-Path $repository 'build.ps1') -Raw
    if ($FailAfterReplace) {
        $replace = '[IO.File]::Replace($outputPath, $destination, $previous)'
        $build = $build.Replace($replace, $replace + '; throw "synthetic failure after replace"')
        if ($FailRestore) {
            $build = $build.Replace('[IO.File]::Copy($previous, $destination, $true)', 'throw "synthetic restore failure"')
        }
    }
    [IO.File]::WriteAllText((Join-Path $directory 'build.ps1'), $build)
    $destination = Join-Path $directory 'dist/win-x64/AI Burger Clock.exe'
    [IO.File]::WriteAllText($destination, 'previous verified executable (synthetic)')
    $previousHash = (Get-FileHash -LiteralPath $destination -Algorithm SHA256).Hash
    $state = [pscustomobject]@{ Published = $null; Tested = $null; PublishArguments = @(); Failure = $null }
    $handle = if ($LockDestination) { [IO.File]::Open($destination, 'Open', 'Read', 'Read') } else { $null }
    try {
        & {
            function dotnet {
                $global:LASTEXITCODE = 0
                if ($args[0] -eq 'publish') {
                    $state.PublishArguments = @($args)
                    $override = @($args | Where-Object { $_ -like '-p:PublishDir=*' })
                    $publishDirectory = if ($override.Count) { $override[0].Substring('-p:PublishDir='.Length) } else { Join-Path $directory 'dist/win-x64' }
                    [IO.Directory]::CreateDirectory($publishDirectory) | Out-Null
                    $state.Published = Join-Path $publishDirectory 'AI Burger Clock.exe'
                    [IO.File]::WriteAllText($state.Published, 'candidate executable (synthetic)')
                }
                Write-Output 'Synthetic dotnet succeeded; no compiler or updater was executed.'
            }
            function Start-Process {
                param($FilePath, $ArgumentList, [switch]$Wait, [switch]$PassThru, $WindowStyle, $RedirectStandardOutput, $RedirectStandardError)
                $state.Tested = $FilePath
                [IO.File]::WriteAllText($RedirectStandardOutput, 'Synthetic self-test fixture')
                [IO.File]::WriteAllText($RedirectStandardError, '')
                [pscustomobject]@{ ExitCode = $SelfTestExitCode }
            }
            try { & (Join-Path $directory 'build.ps1') -Publish:$Publish -ReportGroup synthetic | Out-Host }
            catch { $state.Failure = $_.Exception.Message }
        }
    } finally { if ($handle) { $handle.Dispose() } }
    [pscustomobject]@{ Directory = $directory; Destination = $destination; PreviousHash = $previousHash; CurrentHash = (Get-FileHash -LiteralPath $destination -Algorithm SHA256).Hash; State = $state }
}

function Replace-FunctionBody([string]$Source, [string]$Name, [string]$Body) {
    $tokens = $null; $parseErrors = $null
    $ast = [Management.Automation.Language.Parser]::ParseInput($Source, [ref]$tokens, [ref]$parseErrors)
    if ($parseErrors.Count) { throw 'Fixture source failed to parse.' }
    $function = $ast.Find({ param($node) $node -is [Management.Automation.Language.FunctionDefinitionAst] -and $node.Name -eq $Name }, $true)
    if (-not $function) { throw "Fixture boundary function not found: $Name" }
    $start = $function.Body.Extent.StartOffset
    $length = $function.Body.Extent.EndOffset - $start
    $Source.Remove($start, $length).Insert($start, "{`n$Body`n}")
}

function Invoke-RunnerFixture([int]$Repetitions, [string]$Mode = 'Complete') {
    $directory = Join-Path $fixture "runner-$Repetitions-$Mode"
    [IO.Directory]::CreateDirectory($directory) | Out-Null
    $source = Get-Content -LiteralPath (Join-Path $repository 'test-windows.ps1') -Raw
    # Only OS boundaries are replaced in this isolated script copy. The actual loop,
    # reporting and verdict logic under test remain the repository's current source.
    $source = Replace-FunctionBody $source 'Assert-AppStopped' ''
    # The synthetic process writes a short placeholder, never a GDI+ capture.
    $source = Replace-FunctionBody $source 'Assert-SmokeReportPathLength' ''
    $source = Replace-FunctionBody $source 'Read-TrayRecords' @'
[pscustomobject]@{ Key = 'synthetic-stable-tray-key'; ExecutablePath = $slotExe; UID = 1; IsPromoted = 0 }
'@
    $source = $source.Replace("`$fixedRoot = Join-Path ([Environment]::GetFolderPath('UserProfile')) '.ai-burger-clock-tests'", "`$fixedRoot = Join-Path `$PSScriptRoot 'synthetic-slots'")
    $source = $source.Replace("`$version = (Get-Item -LiteralPath `$sourceExe).VersionInfo.ProductVersion", "`$version = 'synthetic+' + `$SourceCommit")
    $runner = Join-Path $directory 'test-windows.ps1'
    $helper = Join-Path $repository 'tools/WindowsSmokePayload.ps1'
    [void][IO.Directory]::CreateDirectory((Join-Path $directory 'tools'))
    Copy-Item -LiteralPath $helper -Destination (Join-Path $directory 'tools')
    . $helper
    [IO.File]::WriteAllText($runner, $source)
    $payload = Join-Path $directory 'synthetic-source'
    [IO.Directory]::CreateDirectory($payload) | Out-Null
    [IO.File]::WriteAllText((Join-Path $payload 'AI Burger Clock.exe'), 'not an executable; no UI or registry is used')
    $library = Join-Path $payload 'synthetic.dll'
    if ($Mode -ne 'SingleExe') { [IO.File]::WriteAllText($library, 'original') }
    $hash = (Get-WindowsSmokePayload $payload).PayloadSha256
    $exeHash = (Get-FileHash -LiteralPath (Join-Path $payload 'AI Burger Clock.exe')).Hash
    if ($Mode -eq 'WrongExeHash') { $exeHash = '0' * 64 }
    if ($Mode -in 'Changed', 'TaskChanged') { [IO.File]::WriteAllText($library, 'replaced') }
    if ($Mode -eq 'Extra') { [IO.File]::WriteAllText((Join-Path $payload 'extra.dll'), 'extra') }
    if ($Mode -eq 'Missing') { Remove-Item -LiteralPath $library }
    $probe = @{ Starts = 0 }
    $output = & {
        function Start-Sleep { param($Seconds) }
        function Start-Process {
            param($FilePath, $ArgumentList, $WorkingDirectory, $WindowStyle, [switch]$PassThru, $RedirectStandardOutput, $RedirectStandardError)
            $probe.Starts++
            $lines = @('PASS: synthetic smoke')
            if ($Mode -ne 'Incomplete') { $lines += 'SMOKE_COMPLETE' }
            [IO.File]::WriteAllLines($RedirectStandardOutput, [string[]]$lines)
            [IO.File]::WriteAllText($RedirectStandardError, '')
            $images = $ArgumentList[2].Trim('"')
            [IO.File]::WriteAllText((Join-Path $images 'synthetic.png'), 'not an image; counted fixture only')
            $process = [pscustomobject]@{ ExitCode = 0 }
            $process | Add-Member ScriptMethod WaitForExit { param($Milliseconds) $true }
            $process | Add-Member ScriptMethod Dispose { }
            $process
        }
        if ($Mode -eq 'TaskChanged') {
            # Exercise the real request-to-runner arguments without invoking the scheduler.
            . (Join-Path $repository 'tools/WindowsInteractiveTask.ps1')
            $ast = (Get-Command (Join-Path $repository 'tools/Invoke-WindowsSmokeTask.ps1')).ScriptBlock.Ast
            $call = $ast.Find({param($n) $n -is [Management.Automation.Language.CommandAst] -and
                $n.GetCommandName() -eq 'Invoke-InteractiveTaskRequest'}, $true)
            $work = $call.CommandElements[-1].ScriptBlock.GetScriptBlock()
            $request = @{ RequestId = [guid]::NewGuid().ToString('N'); SourceDirectory = 'synthetic-source'
                SourceCommit = 'a' * 40; ExeSha256 = $exeHash; PayloadSha256 = $hash }
            $failure = $null
            try { $probe.Result = & $work $request $directory $directory (Join-Path $directory 'runner.log') }
            catch { $failure = $_.Exception.Message }
            Assert-True ($failure -eq 'DEPLOY:PayloadIdentityMismatch' -and !$probe.ContainsKey('Result')) 'Smoke task rejects a changed DLL before returning success'
            Assert-True ($probe.Starts -eq 0 -and !(Test-Path -LiteralPath (Join-Path $directory 'synthetic-slots'))) 'Smoke task rejects tampering before slot creation or launch'
            return
        }
        & $runner -Slot after -SourceDirectory $payload -SourceCommit ('a' * 40) -ReportGroup synthetic -Repeat $Repetitions `
            -ExpectedPayloadSha256 $hash -ExpectedExeSha256 $exeHash 6>&1 | ForEach-Object { $_.ToString() }
    }
    if ($Mode -eq 'TaskChanged') { return $output }
    $summaryPath = @(Get-ChildItem -LiteralPath (Join-Path $directory 'artifacts') -Filter summary.json -File -Recurse)
    if ($summaryPath.Count -ne 1) { throw 'Expected one isolated runner summary.' }
    $summary = Get-Content -LiteralPath $summaryPath[0].FullName -Raw | ConvertFrom-Json
    $output | Write-Output
    [pscustomobject]@{ Output = @($output); Summary = $summary }
}

if ($Case -in @('All', 'BUILD-01')) {
    foreach ($publish in $false, $true) {
        foreach ($code in 0, 1, 2, 23, -1) {
            $caseName = "self-test-$publish-$code"
            $run = Invoke-BuildFixture $caseName $code -Publish $publish
            $expected = if ($code -eq 0) { !$run.State.Failure } else { $run.State.Failure -eq "Self-test failed: $code" }
            Assert-True ($run.State.Tested -and $expected) "BUILD-01 $caseName checks the exact exit code"
            Assert-True (($run.CurrentHash -ne $run.PreviousHash) -eq ($publish -and $code -eq 0)) "BUILD-01 $caseName replacement policy"
            if ($publish) {
                Assert-True ($run.State.Published -eq $run.State.Tested -and $run.State.Tested -ne $run.Destination) 'BUILD-01 validates the staged publish executable'
                Assert-True (@($run.State.PublishArguments | Where-Object { $_ -like '-p:PublishDir=*' }).Count -eq 1 -and @($run.State.PublishArguments | Where-Object { $_ -like '-p:PublishUrl=*' }).Count -eq 1) 'BUILD-01 overrides both publish-profile paths for the candidate'
            }
        }
    }
    $locked = Invoke-BuildFixture 'locked-destination' 0 -LockDestination
    Assert-True ([bool]$locked.State.Failure) 'BUILD-01 reports an actual locked-destination replacement failure'
    Assert-True ($locked.CurrentHash -eq $locked.PreviousHash) 'BUILD-01 replacement failure preserves the previous dist executable'
    $restored = Invoke-BuildFixture 'restore' 0 -FailAfterReplace
    Assert-True ($restored.State.Failure -eq 'synthetic failure after replace' -and $restored.CurrentHash -eq $restored.PreviousHash -and
        !(Test-Path -LiteralPath (Split-Path $restored.State.Published))) 'BUILD-01 successful restore cleans the staging directory'
    $failed = Invoke-BuildFixture 'failed-restore' 0 -FailAfterReplace -FailRestore
    $backup = Join-Path (Split-Path $failed.State.Published) 'previous.exe'
    Assert-True ($failed.State.Failure -like '*replacement and restore failed*synthetic restore failure*' -and
        $failed.State.Failure.Contains($backup)) 'BUILD-01 restore failure identifies the recovery copy'
    Assert-True ((Test-Path -LiteralPath $backup -PathType Leaf) -and (Get-FileHash -LiteralPath $backup).Hash -eq $failed.PreviousHash) 'BUILD-01 restore failure retains the original bytes'
    # Evaluate the real Portable profile with MSBuild, without restore/build/publish.
    # This separately verifies the global-property precedence assumed by the mock.
    $profile = [Security.SecurityElement]::Escape((Join-Path $repository 'Properties/PublishProfiles/Portable.pubxml'))
    $propertyProject = Join-Path $fixture 'PublishProperties.proj'
    [IO.File]::WriteAllText($propertyProject, "<Project><Import Project=`"$profile`" /></Project>")
    $candidateDirectory = Join-Path $fixture 'msbuild-candidate'
    $properties = & dotnet msbuild $propertyProject '-getProperty:PublishDir,PublishUrl' "-p:PublishDir=$candidateDirectory\" "-p:PublishUrl=$candidateDirectory\" --nologo | ConvertFrom-Json
    Assert-True ($LASTEXITCODE -eq 0) 'BUILD-01 actual MSBuild profile evaluation succeeds without compiling or publishing'
    Assert-True ($properties.Properties.PublishDir -eq "$candidateDirectory\" -and $properties.Properties.PublishUrl -eq "$candidateDirectory\") 'BUILD-01 MSBuild global paths override the real Portable profile dist defaults'
}
if ($Case -in @('All', 'BUILD-05')) {
    Invoke-RunnerFixture 3 TaskChanged
    foreach ($mode in @('Incomplete','Changed','Extra','Missing','WrongExeHash')) {
        $errorText = ''
        try { $null = Invoke-RunnerFixture 1 $mode }
        catch { $errorText = $_.Exception.Message }
        $expected = switch ($mode) {
            'Incomplete' { 'SmokeIncomplete' }
            'WrongExeHash' { 'ExeIdentityMismatch' }
            default { 'PayloadIdentityMismatch' }
        }
        Assert-True ($errorText -match $expected) "Runner rejects $mode ($expected)"
    }
    $single = @(Invoke-RunnerFixture 1 SingleExe)
    $result = $single[-1]
    $result.Output | Write-Output
    Assert-True (-not ($result.Output -match '^Smoke passed; no additional slot tray keys')) 'BUILD-05 a single run does not claim repeated no-growth verification'
    Assert-True ($result.Summary.TrayGrowthVerification.Status -eq 'NotEvaluated' -and $result.Summary.TrayGrowthVerification.Comparisons -eq 0) 'BUILD-05 one-run JSON explicitly reports no-growth not evaluated'
    $repeated = @(Invoke-RunnerFixture 2)
    $result = $repeated[-1]
    Assert-True ($result.Summary.TrayGrowthVerification.Status -eq 'Passed' -and $result.Summary.TrayGrowthVerification.Comparisons -eq 1) 'BUILD-05 two-run JSON reports one actual no-growth comparison'
    Assert-True ([bool]($result.Output -match '^Smoke passed; no additional slot tray keys')) 'BUILD-05 two successful runs retain the verified no-growth conclusion'
}
Write-Output "PASS Windows build-script regressions: $script:checks"
Write-Output "Synthetic fixture evidence: $fixture"
