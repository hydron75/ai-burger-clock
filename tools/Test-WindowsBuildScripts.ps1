#requires -Version 7.0
[CmdletBinding()]
param(
    [ValidateSet('All', 'BUILD-01', 'BUILD-02', 'BUILD-05')][string]$Case = 'All',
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

function New-RunnerFixture([string]$Directory, [switch]$SlotFaults) {
    [IO.Directory]::CreateDirectory($directory) | Out-Null
    $source = Get-Content -LiteralPath (Join-Path $repository 'test-windows.ps1') -Raw
    # Only OS boundaries are replaced in this isolated script copy. The actual loop,
    # reporting and verdict logic under test remain the repository's current source.
    $source = Replace-FunctionBody $source 'Assert-AppStopped' 'if ($probe.Running) { throw "synthetic app running" }'
    # The synthetic process writes a short placeholder, never a GDI+ capture.
    $source = Replace-FunctionBody $source 'Assert-SmokeReportPathLength' ''
    $source = Replace-FunctionBody $source 'Read-TrayRecords' @'
[pscustomobject]@{ Key = 'synthetic-stable-tray-key'; ExecutablePath = $slotExe; UID = 1; IsPromoted = 0 }
'@
    $source = $source.Replace("`$fixedRoot = Join-Path ([Environment]::GetFolderPath('UserProfile')) '.ai-burger-clock-tests'", "`$fixedRoot = Join-Path `$PSScriptRoot 'synthetic-slots'")
    if ($source.Contains('.ai-burger-clock-tests') -or !$source.Contains("`$fixedRoot = Join-Path `$PSScriptRoot 'synthetic-slots'")) {
        throw 'Fixture must use isolated slots.'
    }
    $source = $source.Replace("`$version = (Get-Item -LiteralPath `$sourceExe).VersionInfo.ProductVersion", "`$version = 'synthetic+' + `$SourceCommit")
    if ($SlotFaults) {
        # Interrupt only the fixture copy, leaving real file checks, moves and recovery intact.
        $source = $source.Replace('    [IO.Directory]::Delete($preparing)', @'
    if ($Fault -in 'FinalArrival','FinalUnknown','FinalMarker','RestoreMoveDenied') {
        $late = if ($Fault -eq 'FinalArrival') { 'library A' } else { 'library Z' }
        [IO.File]::WriteAllText((Join-Path $preparing 'A.dll'), $late)
    }
    [IO.Directory]::Delete($preparing)
'@)
        $source = $source.Replace('[IO.File]::Move($saved, $marker)', @'
            if ($Fault -eq 'FinalMarker') { [IO.File]::WriteAllText($marker, 'unowned') }
            if ($Fault -eq 'RestoreMoveDenied') { throw [UnauthorizedAccessException]::new('synthetic restore move denied') }
            [IO.File]::Move($saved, $marker)
'@)
        $source = $source.Replace('    [IO.Directory]::Move($From, $To)', @'
    if ($From -eq $preparing -and $Fault -in 'Rename','Restore') { throw 'synthetic rename failure' }
    if ($From -eq $previous -and $To -eq $slotDirectory -and $Fault -eq 'Restore') { throw 'synthetic restore failure' }
    [IO.Directory]::Move($From, $To)
'@)
        $source = $source.Replace('    Save-Json $scratch $Manifest', @'
    if ($Fault -eq 'Manifest') {
        [IO.File]::WriteAllText($scratch, '{')
        throw 'synthetic manifest failure'
    }
    if ($Fault -eq 'CandidateArray') { $Manifest.PayloadSha256 = @() }
    Save-Json $scratch $Manifest
'@)
        $source = $source.Replace('    if (!$owned) { return }', @'
    if (!$owned) { return }
    if ($Fault -in 'LateFile','LateMatching','ReplacedFile','ReplacedMarker') {
        $target = if ($Fault -eq 'ReplacedMarker') { $markerName } else { 'A.dll' }
        $text = if ($Fault -eq 'LateMatching') { 'library A' } else { 'library Z' }
        [IO.File]::WriteAllText((Join-Path $preparing $target), $text)
    }
'@)
        $source = $source.Replace('        $null = Read-OwnedSlot $slotDirectory -Candidate', @'
        if ($Fault -eq 'Verify') { throw 'synthetic verification failure' }
        $null = Read-OwnedSlot $slotDirectory -Candidate
'@)
    }
    $runner = Join-Path $directory 'test-windows.ps1'
    $helper = Join-Path $repository 'tools/WindowsSmokePayload.ps1'
    [void][IO.Directory]::CreateDirectory((Join-Path $directory 'tools'))
    Copy-Item -LiteralPath $helper -Destination (Join-Path $directory 'tools')
    [IO.File]::WriteAllText($runner, $source)
    $runner
}

function Invoke-RunnerFixture([int]$Repetitions, [string]$Mode = 'Complete') {
    $directory = Join-Path $fixture "runner-$Repetitions-$Mode"
    $runner = New-RunnerFixture $directory
    . (Join-Path $repository 'tools/WindowsSmokePayload.ps1')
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
    $probe = @{ Starts = 0; Running = $false; FixedPath = Join-Path $directory 'synthetic-slots/after' }
    $output = & {
        function Start-Sleep { param($Seconds) }
        function Start-Process {
            param($FilePath, $ArgumentList, $WorkingDirectory, $WindowStyle, [switch]$PassThru, $RedirectStandardOutput, $RedirectStandardError)
            if ($FilePath -ne (Join-Path $probe.FixedPath 'AI Burger Clock.exe') -or $WorkingDirectory -ne $probe.FixedPath) {
                throw 'Runner launched outside its fixed slot.'
            }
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
        $options = if ($Mode -eq 'Default') { @{} } else { @{ Repeat = $Repetitions } }
        & $runner -Slot after -SourceDirectory $payload -SourceCommit ('a' * 40) -ReportGroup synthetic @options `
            -ExpectedPayloadSha256 $hash -ExpectedExeSha256 $exeHash 6>&1 | ForEach-Object { $_.ToString() }
    }
    if ($Mode -eq 'TaskChanged') { return $output }
    $summaryPath = @(Get-ChildItem -LiteralPath (Join-Path $directory 'artifacts') -Filter summary.json -File -Recurse)
    if ($summaryPath.Count -ne 1) { throw 'Expected one isolated runner summary.' }
    $summary = Get-Content -LiteralPath $summaryPath[0].FullName -Raw | ConvertFrom-Json
    $output | Write-Output
    [pscustomobject]@{ Output = @($output); Summary = $summary; Starts = $probe.Starts }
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
function Invoke-SlotAttempt([string]$Source, [string]$Fault = '', [string]$SlotName = 'after') {
    $probe = @{ Starts = 0; Copies = 0; Running = ($Fault -eq 'Running') }
    if ($Fault -eq 'LastHash') {
        function Get-FileHash {
            param($LiteralPath, $InputStream, $Algorithm)
            $hash = Microsoft.PowerShell.Utility\Get-FileHash @PSBoundParameters
            if ((Get-PSCallStack).Command -contains 'Remove-VerifiedSlotFile' -and $File.RelativePath -eq 'A.dll') {
                $path = Join-Path $pending 'A.dll'
                # Attempt a same-length write and a rename after the real last hash.
                try { [IO.File]::WriteAllText($path, 'library Z') }
                catch [IO.IOException] { $probe.WriteBlocked = $true }
                try {
                    [IO.File]::Move($path, "$path.moved")
                    [IO.File]::Move("$path.moved", $path)
                }
                catch [IO.IOException] { $probe.MoveBlocked = $true }
            }
            $hash
        }
    }
    function Start-Process { $probe.Starts++; throw 'Unexpected process start' }
    function Copy-Item {
        param($LiteralPath, $Destination, [switch]$Force)
        $probe.Copies++
        if ($Fault -eq 'SecondCopy' -and $probe.Copies -eq 2) { throw 'synthetic second copy failure' }
        if ($Fault -eq 'Partial' -and $LiteralPath.EndsWith('.dll')) {
            [IO.File]::WriteAllBytes($Destination, [IO.File]::ReadAllBytes($LiteralPath)[0..2])
            throw 'synthetic partial DLL'
        }
        [IO.File]::Copy($LiteralPath, $Destination, $Force.IsPresent)
    }
    $failure = ''
    try {
        & $runner -Slot $SlotName -SourceDirectory $Source -SourceCommit ('a' * 40) -ReportGroup synthetic -StageOnly:(!$Fault -or $Fault -eq 'LastHash') 6>$null
    } catch { $failure = $_.Exception.Message }
    if ($Fault -eq 'LastHash' -and !$failure -and (!$probe['WriteBlocked'] -or !$probe['MoveBlocked'])) { return 'Last hash was not protected' }
    if ($probe.Starts) { throw 'Slot checks must not start an app.' }
    $failure
}

function Get-SlotSnapshot([string]$Path, [switch]$PayloadOnly) {
    @(foreach ($file in (Get-ChildItem -LiteralPath $Path -File -Recurse -Force | Sort-Object FullName)) {
        if ($PayloadOnly -and $file.Name -eq '.aiburgerclock-test-slot.json') { continue }
        [IO.Path]::GetRelativePath($Path, $file.FullName) + '=' + (Get-FileHash -LiteralPath $file.FullName).Hash
    }) -join '|'
}

function Test-SlotCleanup([string]$Mode) {
    $directory = Join-Path $fixture "cleanup-$Mode"
    $runner = New-RunnerFixture $directory -SlotFaults
    $name = if ($Mode -eq 'EmptyBefore') { 'before' } else { 'after' }
    $fixed = Join-Path $directory "synthetic-slots/$name"
    $pending = "$fixed.preparing"
    $markerName = '.aiburgerclock-test-slot.json'
    $marker = Join-Path $fixed $markerName
    if (Invoke-SlotAttempt $a -SlotName $name) { throw 'Could not stage the cleanup fixture.' }
    $original = Get-SlotSnapshot $fixed
    if ($Mode -eq 'LastHash') {
        $failure = Invoke-SlotAttempt $b $Mode
        Assert-True (!$failure -and !(Test-Path -LiteralPath $pending) -and
            (Get-SlotSnapshot $fixed -PayloadOnly) -ceq (Get-SlotSnapshot $b)) 'BUILD-02 last hash blocks writes and renames until deletion'
        return
    }
    if ($Mode -eq 'RestoreMoveDenied') {
        $markerHash = (Get-FileHash -LiteralPath $marker).Hash
        $failure = Invoke-SlotAttempt $b $Mode
        $saved = @(Get-ChildItem -LiteralPath (Split-Path $fixed) -File -Force -Filter '*.tmp')
        Assert-True ($failure -and !(Test-Path -LiteralPath (Join-Path $pending $markerName)) -and $saved.Count -eq 1 -and
            (Get-FileHash -LiteralPath $saved[0].FullName).Hash -ceq $markerHash) 'BUILD-02 failed restore move keeps the only copy of the original manifest'
        Assert-True ($failure.Contains($saved[0].Name)) 'BUILD-02 restore failure identifies the retained manifest'
        return
    }
    if ($Mode -eq 'FinalMarker') {
        $failure = Invoke-SlotAttempt $b $Mode
        Assert-True ($failure -and [IO.File]::ReadAllText((Join-Path $pending $markerName)) -ceq 'unowned' -and
            [IO.File]::ReadAllText((Join-Path $pending 'A.dll')) -ceq 'library Z' -and
            !(Get-ChildItem -LiteralPath (Split-Path $fixed) -File -Force -Filter '*.tmp')) 'BUILD-02 competing marker is preserved without orphaning the recovery copy'
        return
    }
    if ($Mode -in 'FinalArrival','FinalUnknown') {
        $markerHash = (Get-FileHash -LiteralPath $marker).Hash
        $failure = Invoke-SlotAttempt $b $Mode
        $late = Join-Path $pending 'A.dll'
        $text = if ($Mode -eq 'FinalArrival') { 'library A' } else { 'library Z' }
        Assert-True ($failure -and [IO.File]::ReadAllText($late) -ceq $text -and (Test-Path -LiteralPath (Join-Path $pending $markerName)) -and
            (Get-FileHash -LiteralPath (Join-Path $pending $markerName)).Hash -eq $markerHash) "BUILD-02 $Mode preserves ownership on final directory failure"
        $retry = Invoke-SlotAttempt $c
        if ($Mode -eq 'FinalArrival') {
            Assert-True (!$retry -and !(Test-Path -LiteralPath $pending) -and
                (Get-SlotSnapshot $fixed -PayloadOnly) -ceq (Get-SlotSnapshot $c)) 'BUILD-02 retries cleanup of a late verified file'
        } else {
            Assert-True ($retry -like '*differs from the manifest*' -and [IO.File]::ReadAllText($late) -ceq $text -and
                (Get-SlotSnapshot $fixed -PayloadOnly) -ceq (Get-SlotSnapshot $b)) 'BUILD-02 refuses unverified bytes on retry'
        }
        return
    }
    if ($Mode -in 'LinkedFile','LinkedMarker') {
        $target = if ($Mode -eq 'LinkedMarker') { $marker } else { Join-Path $fixed 'A.dll' }
        $outside = Join-Path $directory 'outside'
        $null = New-Item -ItemType HardLink -Path $outside -Target $target
        (Get-Item -LiteralPath $outside).IsReadOnly = $true
        $failure = Invoke-SlotAttempt $b
        Assert-True ($failure -like '*hard link*' -and (Get-Item -LiteralPath $outside).IsReadOnly -and
            (Get-SlotSnapshot $fixed) -ceq $original -and !(Test-Path -LiteralPath $pending)) "BUILD-02 $Mode is refused before swapping and preserves external attributes"
        return
    }
    if ($Mode -in 'MissingHash','InvalidHash','ArrayHash') {
        $legacy = Get-Content -LiteralPath $marker -Raw | ConvertFrom-Json
        $legacy.PSObject.Properties.Remove('PayloadSha256')
        $absent = $legacy.Files | Where-Object RelativePath -eq 'A.dll'
        switch ($Mode) {
            MissingHash { $absent.PSObject.Properties.Remove('SHA256') }
            InvalidHash { $absent.SHA256 = 'x' * 64 }
            ArrayHash { $absent.SHA256 = @() }
        }
        [void][IO.Directory]::CreateDirectory($pending)
        $legacy | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $pending $markerName)
        $before = Get-SlotSnapshot $pending
        $failure = Invoke-SlotAttempt $b
        Assert-True ($failure -like '*file hash*' -and (Get-SlotSnapshot $pending) -ceq $before -and
            (Get-SlotSnapshot $fixed) -ceq $original) "BUILD-02 $Mode is rejected even for an absent legacy file"
        return
    }
    if ($Mode -in 'EmptyBefore','EmptyAfter','ReadOnly') {
        if ($Mode -eq 'ReadOnly') {
            (Get-Item -LiteralPath (Join-Path $fixed 'A.dll')).IsReadOnly = $true
            (Get-Item -LiteralPath $marker).IsReadOnly = $true
        } else {
            # Legacy in-place staging removed nested/extra.dll but left nested behind.
            $empty = Join-Path $fixed 'nested'
            [void][IO.Directory]::CreateDirectory($empty)
            $failure = Invoke-SlotAttempt $b Rename $name
            Assert-True ($failure -eq 'synthetic rename failure' -and (Test-Path -LiteralPath $empty -PathType Container) -and
                (Get-SlotSnapshot $fixed) -ceq $original) "BUILD-02 $Mode restores the legacy slot after a failed rename"
        }
        foreach ($next in $b, $c) {
            $failure = Invoke-SlotAttempt $next -SlotName $name
            Assert-True (!$failure -and (Get-SlotSnapshot $fixed -PayloadOnly) -ceq (Get-SlotSnapshot $next) -and
                !(Test-Path -LiteralPath $pending)) "BUILD-02 $Mode replaces and cleans up for $(Split-Path $next -Leaf)"
        }
        return
    }
    if ($Mode -in 'LateFile','LateMatching','ReplacedFile','ReplacedMarker') {
        [void][IO.Directory]::CreateDirectory($pending)
        [IO.File]::Copy($marker, (Join-Path $pending $markerName))
        if ($Mode -eq 'ReplacedFile') {
            [IO.File]::Copy((Join-Path $fixed 'A.dll'), (Join-Path $pending 'A.dll'))
        }
        $target = if ($Mode -eq 'ReplacedMarker') { $markerName } else { 'A.dll' }
        $expected = if ($Mode -eq 'LateMatching') { 'library A' } else { 'library Z' }
        $failure = Invoke-SlotAttempt $b $Mode
        $path = Join-Path $pending $target
        Assert-True ($failure -and (Test-Path -LiteralPath $path -PathType Leaf) -and [IO.File]::ReadAllText($path) -ceq $expected -and
            (Get-SlotSnapshot $fixed) -ceq $original) "BUILD-02 $Mode refuses cleanup and retains the unverified bytes"
        return
    }
    if ($Mode -ne 'CandidateArray') {
        $bad = Get-Content -LiteralPath $marker -Raw | ConvertFrom-Json
        switch ($Mode) {
            HashArray { $bad.PayloadSha256 = @() }
            HashNumber { $bad.PayloadSha256 = 123 }
            HashShort { $bad.PayloadSha256 = 'a' * 63 }
        }
        $bad | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $marker
    }
    $before = Get-SlotSnapshot $fixed
    $failure = Invoke-SlotAttempt $b $Mode
    Assert-True ($failure -eq 'Invalid slot manifest hash format.' -and (Get-SlotSnapshot $fixed) -ceq $before) "BUILD-02 $Mode rejects malformed aggregate hash before comparison"
}

if ($Case -in @('All', 'BUILD-02')) {
    $directory = Join-Path $fixture 'slot'
    $runner = New-RunnerFixture $directory -SlotFaults
    $root = Join-Path $directory 'synthetic-slots'
    $fixed = Join-Path $root 'after'
    $pending = "$fixed.preparing"
    $saved = "$fixed.previous"
    $marker = Join-Path $fixed '.aiburgerclock-test-slot.json'
    $a = Join-Path $directory 'A'
    $b = Join-Path $directory 'B'
    $c = Join-Path $directory 'C'
    [void][IO.Directory]::CreateDirectory($c)
    [IO.File]::WriteAllText((Join-Path $c 'AI Burger Clock.exe'), 'single C')
    foreach ($src in $a, $b) {
        [void][IO.Directory]::CreateDirectory($src)
        $name = Split-Path -Leaf $src
        [IO.File]::WriteAllText((Join-Path $src 'AI Burger Clock.exe'), "synthetic $name")
        [IO.File]::WriteAllText((Join-Path $src "$name.dll"), "library $name")
    }
    [void][IO.Directory]::CreateDirectory((Join-Path $b 'nested'))
    [IO.File]::WriteAllText((Join-Path $b 'nested/extra.dll'), 'additional DLL')
    foreach ($test in 'EmptyBefore','EmptyAfter','ReadOnly','LateFile','LateMatching','ReplacedFile','ReplacedMarker',
        'HashArray','HashNumber','HashShort','CandidateArray','LastHash','FinalArrival','FinalUnknown',
        'FinalMarker','RestoreMoveDenied','LinkedFile','LinkedMarker','MissingHash','InvalidHash','ArrayHash') {
        Test-SlotCleanup $test
    }
    Assert-True ((Invoke-SlotAttempt $b SecondCopy) -eq 'synthetic second copy failure' -and
        !(Test-Path -LiteralPath $fixed) -and @(Get-ChildItem -LiteralPath $pending -File -Exclude '*.json').Count -eq 1) 'BUILD-02 empty slot stays absent after one file'
    Assert-True ((Invoke-SlotAttempt $a) -eq '') 'BUILD-02 stages A without launching after interrupted first use'
    $original = Get-SlotSnapshot $fixed
    $failed = Invoke-SlotAttempt $b SecondCopy
    $intact = (Get-SlotSnapshot $fixed) -ceq $original
    $retry = Invoke-SlotAttempt $b
    Assert-True ($failed -eq 'synthetic second copy failure' -and $intact -and !$retry) "BUILD-02 second copy failure preserves A and allows B retry (failure=$failed, intact=$intact, retry=$retry)"
    Assert-True ((Get-SlotSnapshot $fixed -PayloadOnly) -ceq (Get-SlotSnapshot $b)) 'BUILD-02 B replaces the old DLL set including a nested file'
    $complete = Get-Content -LiteralPath $marker -Raw | ConvertFrom-Json
    Assert-True ($complete.Format -eq 'AiBurgerClock.WindowsTestSlot.v1' -and $complete.Slot -eq 'after' -and
        $complete.Directory -eq $fixed -and ($complete.PSObject.Properties.Name -join ',') -ceq
        'Format,Slot,Directory,SourceCommit,ProductVersion,PayloadSha256,Files') 'BUILD-02 fixed path and v1 manifest are unchanged'
    $complete.PSObject.Properties.Remove('PayloadSha256')
    $complete | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $marker
    Assert-True (!(Invoke-SlotAttempt $a) -and (Get-SlotSnapshot $fixed) -ceq $original) 'BUILD-02 accepts an earlier v1 manifest without the aggregate hash'

    foreach ($fault in 'Partial','Manifest','Rename','Verify') {
        $expected = switch ($fault) {
            Partial { 'synthetic partial DLL' }
            Manifest { 'synthetic manifest failure' }
            Rename { 'synthetic rename failure' }
            Verify { 'synthetic verification failure' }
        }
        $errorText = Invoke-SlotAttempt $b $fault
        Assert-True ($errorText -eq $expected -and (Get-SlotSnapshot $fixed) -ceq $original) "BUILD-02 $fault keeps A and its manifest intact"
        Assert-True (!(Invoke-SlotAttempt $b) -and (Get-SlotSnapshot $fixed -PayloadOnly) -ceq (Get-SlotSnapshot $b)) "BUILD-02 B can retry after $fault"
        Assert-True (!(Invoke-SlotAttempt $a)) "BUILD-02 restores A after $fault retry"
    }
    $errorText = Invoke-SlotAttempt $b Restore
    Assert-True ($errorText -like '*Slot restore failed*synthetic restore failure*' -and
        !(Test-Path -LiteralPath $fixed) -and (Get-SlotSnapshot $saved) -ceq $original) 'BUILD-02 failed second rename and failed rollback retain A beside the absent slot'
    # The on-disk state is the same as a hard interruption immediately after the first rename.
    Assert-True ((Invoke-SlotAttempt $c Manifest) -eq 'synthetic manifest failure' -and
        (Get-SlotSnapshot $fixed) -ceq $original) 'BUILD-02 interrupted first rename restores A before attempting C'
    Assert-True ((Invoke-SlotAttempt $b Rename) -eq 'synthetic rename failure') 'BUILD-02 prepare complete B next to A'
    [IO.Directory]::Move($fixed, $saved)
    [IO.Directory]::Move($pending, $fixed)
    Assert-True ((Invoke-SlotAttempt $c Restore) -like '*Slot restore failed*' -and
        (Get-SlotSnapshot $saved) -ceq $original -and !(Test-Path -LiteralPath $fixed)) 'BUILD-02 recovery after both renames can itself be interrupted'
    Assert-True (!(Invoke-SlotAttempt $c) -and (Get-SlotSnapshot $fixed -PayloadOnly) -ceq (Get-SlotSnapshot $c) -and
        !(Test-Path -LiteralPath $pending) -and !(Test-Path -LiteralPath $saved)) 'BUILD-02 next request installs exactly single-EXE C'

    $lock = [IO.File]::Open((Join-Path $root 'runner.lock'), 'Open', 'ReadWrite', 'None')
    try {
        $before = Get-SlotSnapshot $fixed
        Assert-True ((Invoke-SlotAttempt $a Locked) -like '*holds the lock*' -and (Get-SlotSnapshot $fixed) -ceq $before) 'BUILD-02 held lock blocks staging'
    } finally { $lock.Dispose() }
    Assert-True ((Invoke-SlotAttempt $a Running) -eq 'synthetic app running' -and (Get-SlotSnapshot $fixed) -ceq $before) 'BUILD-02 running app blocks staging'

    foreach ($fault in 'Unknown','UnknownNested','Modified','Owner','Junction','PendingUnknown','PreviousModified') {
        $directory = Join-Path $fixture $fault
        $runner = New-RunnerFixture $directory
        $root = Join-Path $directory 'synthetic-slots'
        $fixed = Join-Path $root 'after'
        if (Invoke-SlotAttempt $a) { throw 'Could not stage the isolated refusal fixture.' }
        switch ($fault) {
            Unknown { [IO.File]::WriteAllText((Join-Path $fixed 'other.dll'), 'unowned') }
            UnknownNested {
                $nested = Join-Path $fixed 'nested'
                [void][IO.Directory]::CreateDirectory($nested)
                $unknown = Join-Path $nested 'other.dll'
                [IO.File]::WriteAllText($unknown, 'unowned')
                (Get-Item -LiteralPath $unknown).IsReadOnly = $true
            }
            Modified { [IO.File]::WriteAllText((Join-Path $fixed 'A.dll'), 'library Z') }
            Owner {
                $path = Join-Path $fixed '.aiburgerclock-test-slot.json'
                $bad = Get-Content -LiteralPath $path -Raw | ConvertFrom-Json
                $bad.Slot = 'before'
                $bad | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $path
            }
            Junction { $null = New-Item -ItemType Junction -Path (Join-Path $fixed 'link') -Target $c }
            PendingUnknown {
                Copy-Item -LiteralPath $fixed -Destination "$fixed.preparing" -Recurse
                [IO.File]::WriteAllText((Join-Path "$fixed.preparing" 'other.dll'), 'unowned')
            }
            PreviousModified {
                [IO.Directory]::Move($fixed, "$fixed.previous")
                [IO.File]::WriteAllText((Join-Path "$fixed.previous" 'A.dll'), 'library Z')
            }
        }
        $before = Get-SlotSnapshot $root
        $errorText = Invoke-SlotAttempt $b $fault
        Assert-True ($errorText -match 'Unexpected file|Unexpected directory|differs from the manifest|ownership mismatch|Reparse point refused' -and
            (Get-SlotSnapshot $root) -ceq $before) "BUILD-02 $fault is refused without changing any file"
        if ($fault -eq 'UnknownNested') {
            Assert-True ((Get-Item -LiteralPath $unknown).IsReadOnly) 'BUILD-02 unowned file retains its read-only attribute'
        }
        if ($fault -eq 'Junction') {
            Assert-True ((Get-Item -LiteralPath (Join-Path $fixed 'link')).LinkType -eq 'Junction' -and
                [IO.File]::ReadAllText((Join-Path $c 'AI Burger Clock.exe')) -eq 'single C') 'BUILD-02 junction and target both untouched'
        }
    }
    $default = @(Invoke-RunnerFixture 3 Default)[-1]
    Assert-True ($default.Starts -eq 3 -and $default.Summary.Runs.Count -eq 3 -and
        $default.Summary.TrayGrowthVerification.Status -eq 'Passed') 'BUILD-02 default loop launches three synthetic processes at the fixed path'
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
