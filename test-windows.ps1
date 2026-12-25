#requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateSet('before', 'after')][string]$Slot,
    [Parameter(Mandatory)][string]$SourceDirectory,
    [Parameter(Mandatory)][ValidatePattern('^[0-9a-fA-F]{40}$')][string]$SourceCommit,
    [Parameter(Mandatory)][ValidatePattern('^[a-zA-Z0-9][a-zA-Z0-9._-]{0,79}$')][string]$ReportGroup,
    [ValidateRange(1, 20)][int]$Repeat = 3,
    [ValidatePattern('^[a-fA-F0-9]{64}$')][string]$ExpectedPayloadSha256,
    [ValidatePattern('^[a-fA-F0-9]{64}$')][string]$ExpectedExeSha256,
    [switch]$StageOnly,
    [switch]$NoForceStop
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
if (-not $IsWindows) { throw 'This runner requires Windows and PowerShell 7.' }
. (Join-Path $PSScriptRoot 'tools/WindowsSmokePayload.ps1')
$Slot = $Slot.ToLowerInvariant()
$exeName = 'AI Burger Clock.exe'
$markerName = '.aiburgerclock-test-slot.json'
# A user-profile directory avoids packaged-desktop AppData virtualization changing the registered EXE path.
$fixedRoot = Join-Path ([Environment]::GetFolderPath('UserProfile')) '.ai-burger-clock-tests'
$slotDirectory = Join-Path $fixedRoot $Slot
$preparing = "$slotDirectory.preparing"
$previous = "$slotDirectory.previous"
$slotExe = Join-Path $slotDirectory $exeName
$sourceDirectoryPath = (Resolve-Path -LiteralPath $SourceDirectory).Path
$sourceExe = Join-Path $sourceDirectoryPath $exeName
$reportBase = Join-Path $PSScriptRoot "artifacts\$ReportGroup\windows-tests\$Slot"
$ownerFormat = 'AiBurgerClock.WindowsTestSlot.v1'

function Test-Within([string]$Child, [string]$Parent) {
    $childPath = [IO.Path]::GetFullPath($Child).TrimEnd('\')
    $parentPath = [IO.Path]::GetFullPath($Parent).TrimEnd('\')
    return $childPath.Equals($parentPath, [StringComparison]::OrdinalIgnoreCase) -or
        $childPath.StartsWith($parentPath + '\', [StringComparison]::OrdinalIgnoreCase)
}

function Get-SlotFile([string]$Directory, [string]$RelativePath) {
    if ([IO.Path]::IsPathRooted($RelativePath) -or $RelativePath -eq $markerName -or $RelativePath.Contains(':')) {
        throw 'Invalid slot manifest path.'
    }
    $path = [IO.Path]::GetFullPath((Join-Path $Directory $RelativePath))
    if (!(Test-Within $path $Directory) -or [IO.Path]::GetRelativePath($Directory, $path) -cne $RelativePath) {
        throw 'Slot manifest escapes its directory.'
    }
    Assert-NoReparse $path
    return $path
}

function Save-Json([string]$Path, $Value) {
    [IO.File]::WriteAllText($Path, (ConvertTo-Json -InputObject $Value -Depth 12), [Text.UTF8Encoding]::new($false))
}

function Assert-SmokeReportPathLength([string]$ImageDirectory) {
    # AccountQuotaUiChecks writes the longest capture name and its layout sidecar.
    $longest = Join-Path $ImageDirectory 'viewport-192dpi-large-quota-reopen-small-expected.png.layout.json'
    if ($longest.Length -gt 248) {
        Write-Warning "Smoke report path requires $($longest.Length) characters (limit 248). Shorten ReportGroup or the checkout path."
        throw 'DEPLOY:ReportPathTooLong'
    }
}

function Assert-AppStopped {
    $running = @(Get-CimInstance Win32_Process -Filter "Name = 'AI Burger Clock.exe'" -ErrorAction Stop)
    if ($running.Count) { throw 'AI Burger Clock is running. Exit it normally before staging or running smoke; no process was stopped.' }
}

function Read-TrayRecords {
    $root = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey('Control Panel\NotifyIconSettings', $false)
    if (-not $root) { throw 'Windows NotifyIconSettings is unavailable; tray-history growth cannot be verified.' }
    try {
        foreach ($id in ($root.GetSubKeyNames() | Sort-Object)) {
            $key = $root.OpenSubKey($id, $false)
            if (-not $key) { continue }
            try {
                $path = [string]$key.GetValue('ExecutablePath')
                if ([IO.Path]::GetFileName($path) -ieq $exeName) {
                    [pscustomobject]@{ Key = $id; ExecutablePath = $path; UID = $key.GetValue('UID'); IsPromoted = $key.GetValue('IsPromoted') }
                }
            } finally { $key.Dispose() }
        }
    } finally { $root.Dispose() }
}

# Verify and mark the same file for deletion. Reopening by path would allow a swap.
if (-not ('WindowsTestSlotFile' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

public static class WindowsTestSlotFile
{
    [StructLayout(LayoutKind.Sequential)]
    private struct FileInfoByHandle
    {
        public FileAttributes Attributes;
        public System.Runtime.InteropServices.ComTypes.FILETIME Creation, Access, Write;
        public uint Volume, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFile(string path, uint access, FileShare share,
        IntPtr security, FileMode mode, uint flags, IntPtr template);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetFileInformationByHandle(SafeFileHandle file, out FileInfoByHandle info);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetFileInformationByHandle(SafeFileHandle file, int kind, ref uint flags, uint size);

    public static FileStream Open(string path, bool remove)
    {
        const uint GenericRead = 0x80000000, DeleteAccess = 0x10000, OpenReparsePoint = 0x200000;
        path = Path.GetFullPath(path);
        if (!path.StartsWith(@"\\?\"))
            path = path.StartsWith(@"\\") ? @"\\?\UNC\" + path.Substring(2) : @"\\?\" + path;
        var handle = CreateFile(path, GenericRead | (remove ? DeleteAccess : 0), FileShare.Read,
            IntPtr.Zero, FileMode.Open, OpenReparsePoint, IntPtr.Zero);
        try
        {
            if (handle.IsInvalid || !GetFileInformationByHandle(handle, out var info))
                throw new Win32Exception(Marshal.GetLastWin32Error());
            if ((info.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Reparse point refused in slot.");
            if (info.Links != 1)
                throw new IOException("Slot hard link refused.");
            return new FileStream(handle, FileAccess.Read);
        }
        catch { handle.Dispose(); throw; }
    }

    public static void MarkForDeletion(SafeFileHandle handle)
    {
        // Ignore read-only for this disposition without changing file attributes.
        const int FileDispositionInfoEx = 21;
        const uint Delete = 1, PosixSemantics = 2, IgnoreReadOnly = 0x10;
        uint flags = Delete | PosixSemantics | IgnoreReadOnly;
        if (!SetFileInformationByHandle(handle, FileDispositionInfoEx, ref flags, sizeof(uint)))
            throw new Win32Exception(Marshal.GetLastWin32Error());
    }
}
'@
}

function Assert-SlotFile([string]$Path, $File, [switch]$Remove) {
    if (!(Test-Path -LiteralPath $Path -PathType Leaf)) {
        throw "Staged payload differs from the manifest: $($File.RelativePath)"
    }
    $stream = [WindowsTestSlotFile]::Open($Path, $Remove.IsPresent)
    try {
        if ($stream.Length -ne $File.Length -or (Get-FileHash -InputStream $stream -Algorithm SHA256).Hash -ne $File.SHA256) {
            throw "Staged payload differs from the manifest: $($File.RelativePath)"
        }
        if ($Remove) { [WindowsTestSlotFile]::MarkForDeletion($stream.SafeFileHandle) }
    } finally { $stream.Dispose() }
}

function Assert-Payload($Files, [string]$Directory = $slotDirectory, [switch]$Partial) {
    Assert-NoReparse $Directory
    $rootMarker = Join-Path $Directory $markerName
    $expectedPaths = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($file in $Files) {
        if (!$file.PSObject.Properties['SHA256'] -or $file.SHA256 -isnot [string] -or $file.SHA256 -cnotmatch '\A[0-9a-fA-F]{64}\z') {
            throw 'Invalid slot file hash format.'
        }
        Assert-RuntimePath $file.RelativePath
        $path = Get-SlotFile $Directory $file.RelativePath
        if (-not $expectedPaths.Add($path)) { throw 'Duplicate canonical path in the payload manifest.' }
        if ($Partial -and !(Test-Path -LiteralPath $path)) { continue }
        Assert-SlotFile $path $file
        if ($Partial) { $file } # Only files actually verified may be removed.
    }
    foreach ($item in (Get-ChildItem -LiteralPath $Directory -Force -Recurse)) {
        Assert-NoReparse $item.FullName
        # Legacy slots can retain empty directories. Still check every descendant and link.
        if (!$item.PSIsContainer -and $item.FullName -ne $rootMarker -and !$expectedPaths.Contains($item.FullName)) {
            throw 'Unexpected file in the staged payload.'
        }
    }
}

function Read-OwnedSlot([string]$Directory, [switch]$Partial, [switch]$Candidate) {
    Assert-NoReparse $Directory
    if (!(Test-Path -LiteralPath $Directory)) {
        if ($Candidate) { throw 'Candidate slot missing.' }
        return
    }
    if (!(Test-Path -LiteralPath $Directory -PathType Container)) { throw 'Expected a slot directory.' }
    $marker = Join-Path $Directory $markerName
    Assert-NoReparse $marker
    if (!(Test-Path -LiteralPath $marker -PathType Leaf)) {
        if (!$Candidate -and !(Get-ChildItem -LiteralPath $Directory -Force)) { return }
        throw 'Nonempty slot has no ownership manifest; nothing was overwritten.'
    }
    $reader = [IO.BinaryReader]::new([WindowsTestSlotFile]::Open($marker, $false))
    try { $bytes = $reader.ReadBytes($reader.BaseStream.Length) }
    finally { $reader.Dispose() }
    $owned = [Text.Encoding]::UTF8.GetString($bytes).TrimStart([char]0xFEFF) | ConvertFrom-Json
    # The v1 manifest always names the fixed destination, including while moved aside.
    if ($owned.Format -isnot [string] -or $owned.Format -ne $ownerFormat -or
        $owned.Slot -isnot [string] -or $owned.Slot -ne $Slot -or
        $owned.Directory -isnot [string] -or $owned.Directory -ne $slotDirectory -or
        $owned.SourceCommit -notmatch '^[a-f0-9]{40}$' -or
        !$owned.ProductVersion.EndsWith('+' + $owned.SourceCommit, [StringComparison]::OrdinalIgnoreCase) -or
        $owned.Files -isnot [array] -or $exeName -notin $owned.Files.RelativePath) { throw 'Slot ownership mismatch.' }
    # Early v1 slots predate the aggregate hash. Always verify the individual files.
    if ($owned.PSObject.Properties['PayloadSha256']) {
        if ($owned.PayloadSha256 -isnot [string] -or $owned.PayloadSha256 -cnotmatch '\A[0-9a-fA-F]{64}\z') {
            throw 'Invalid slot manifest hash format.'
        }
        if ($owned.PayloadSha256 -ne (Get-WindowsSmokePayloadHash $owned.Files)) { throw 'Slot manifest hash mismatch.' }
    }
    if ($Candidate -and ($owned.SourceCommit -ne $SourceCommit -or $owned.ProductVersion -ne $version -or
        $owned.PayloadSha256 -ne $payload.PayloadSha256)) { throw 'Candidate slot identity mismatch.' }
    if ($Partial) {
        return @{
            Files = @(Assert-Payload $owned.Files $Directory -Partial)
            MarkerBytes = $bytes
            Marker = @{ RelativePath = $markerName; Length = $bytes.Length
                SHA256 = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($bytes)) }
        }
    }
    Assert-Payload $owned.Files $Directory
    $owned
}

function Remove-VerifiedSlotFile([string]$Path, $File) {
    Assert-NoReparse $Path
    Assert-SlotFile $Path $File -Remove
}

function Clear-Preparation {
    # Only this directory may contain a verified subset, during either copy or cleanup.
    $owned = Read-OwnedSlot $preparing -Partial
    if (!$owned) { return }
    $marker = Join-Path $preparing $markerName
    Assert-NoReparse $marker
    Assert-SlotFile $marker $owned.Marker
    foreach ($file in $owned.Files) {
        Remove-VerifiedSlotFile (Get-SlotFile $preparing $file.RelativePath) $file
    }
    foreach ($dir in (Get-ChildItem -LiteralPath $preparing -Directory -Force -Recurse | Sort-Object FullName -Descending)) {
        Assert-NoReparse $dir.FullName
        [IO.Directory]::Delete($dir.FullName)
    }
    if (Get-ChildItem -LiteralPath $preparing -Force | Where-Object Name -ne $markerName) {
        throw 'Unexpected file in the staged payload.'
    }
    Remove-VerifiedSlotFile $marker $owned.Marker
    try {
        [IO.Directory]::Delete($preparing)
    } catch {
        # A late file can prevent removal. Restore the original manifest without
        # overwriting a new marker, so the next request can verify the subset.
        Assert-NoReparse $preparing
        if ((Test-Path -LiteralPath $preparing -PathType Container) -and !(Test-Path -LiteralPath $marker)) {
            $saved = Join-Path $fixedRoot ('.' + [guid]::NewGuid().ToString('N') + '.tmp')
            $output = [IO.File]::Open($saved, 'CreateNew', 'Write', 'None')
            try { $output.Write($owned.MarkerBytes, 0, $owned.MarkerBytes.Length) } finally { $output.Dispose() }
            try {
                [IO.File]::Move($saved, $marker)
            } catch {
                if (![IO.File]::Exists($marker)) {
                    throw "Slot manifest restore failed. Recovery copy retained: $([IO.Path]::GetFileName($saved))"
                }
                Remove-VerifiedSlotFile $saved $owned.Marker
                throw
            }
        }
        throw
    }
}

function Move-SlotDirectory([string]$From, [string]$To) {
    Assert-NoReparse $From
    Assert-NoReparse $To
    [IO.Directory]::Move($From, $To)
}

function Restore-PreviousSlot {
    try {
        Move-SlotDirectory $previous $slotDirectory
    } catch { throw "Slot restore failed. Previous slot retained at $previous. $($_.Exception.Message)" }
}

function Install-Slot($Manifest) {
    # Resolve interruptions under runner.lock before creating the fixed slot.
    $current = Read-OwnedSlot $slotDirectory
    $saved = Read-OwnedSlot $previous
    if (Test-Path -LiteralPath $previous) {
        if (!$saved) { throw 'Previous slot has no ownership manifest.' }
        if (Test-Path -LiteralPath $slotDirectory) {
            if (!$current -or (Test-Path -LiteralPath $preparing)) { throw 'Ambiguous interrupted slot swap.' }
            # Both renames completed. Roll back the uncommitted candidate before retrying.
            Move-SlotDirectory $slotDirectory $preparing
        }
        Restore-PreviousSlot
        $current = $saved
    }
    Clear-Preparation

    # Publish only complete files into preparation. A torn write never takes an owned name.
    $scratch = Join-Path $fixedRoot ('.' + [guid]::NewGuid().ToString('N') + '.tmp')
    [void][IO.Directory]::CreateDirectory($preparing)
    Save-Json $scratch $Manifest
    [IO.File]::Move($scratch, (Join-Path $preparing $markerName))
    foreach ($file in $Manifest.Files) {
        $destination = Get-SlotFile $preparing $file.RelativePath
        [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($destination))
        Copy-Item -LiteralPath (Join-Path $sourceDirectoryPath $file.RelativePath) -Destination $scratch
        if ((Get-FileHash -LiteralPath $scratch).Hash -ne $file.SHA256) { throw 'Payload changed during copy.' }
        [IO.File]::Move($scratch, $destination)
    }
    $null = Read-OwnedSlot $preparing -Candidate
    Assert-AppStopped
    if ($current) { Move-SlotDirectory $slotDirectory $previous }
    elseif (Test-Path -LiteralPath $slotDirectory) { [IO.Directory]::Delete($slotDirectory) }
    $installed = $false
    try {
        Move-SlotDirectory $preparing $slotDirectory
        $installed = $true
        $null = Read-OwnedSlot $slotDirectory -Candidate
        # Retire the previous slot only after final verification. Cleanup can then be resumed.
        if ($current) { Move-SlotDirectory $previous $preparing }
    } catch {
        if ($installed) { Move-SlotDirectory $slotDirectory $preparing }
        if ($current) { Restore-PreviousSlot }
        throw
    }
    if ($current) { Clear-Preparation }
}

Assert-NoReparse $sourceDirectoryPath
Assert-NoReparse $fixedRoot
Assert-NoReparse $reportBase
if (-not (Test-Path -LiteralPath $sourceExe -PathType Leaf)) { throw 'Source executable is missing.' }
if ((Test-Within $sourceDirectoryPath $fixedRoot) -or (Test-Within $fixedRoot $sourceDirectoryPath) -or
    (Test-Within $reportBase $fixedRoot) -or (Test-Within $fixedRoot $reportBase) -or
    (Test-Within $reportBase $sourceDirectoryPath) -or (Test-Within $sourceDirectoryPath $reportBase)) {
    throw 'Source, fixed slots, and reports must not overlap.'
}
$kst = [TimeZoneInfo]::ConvertTimeBySystemTimeZoneId([DateTime]::UtcNow, 'Korea Standard Time')
$session = Join-Path $reportBase ($kst.ToString('yyyyMMdd-HHmmss-fff') + '-' + [Guid]::NewGuid().ToString('N').Substring(0, 6))
if (-not $StageOnly) {
    # Every supported run number uses two digits.
    Assert-SmokeReportPathLength (Join-Path $session 'run-01\images')
}
$version = (Get-Item -LiteralPath $sourceExe).VersionInfo.ProductVersion
if (-not $version.EndsWith('+' + $SourceCommit, [StringComparison]::OrdinalIgnoreCase)) {
    throw "Source executable commit does not match -SourceCommit. ProductVersion: $version"
}
$payload = Get-WindowsSmokePayload $sourceDirectoryPath
$files = $payload.Files
if ($ExpectedPayloadSha256 -and $payload.PayloadSha256 -ne $ExpectedPayloadSha256) {
    throw 'DEPLOY:PayloadIdentityMismatch'
}
if ($ExpectedExeSha256 -and !($files | Where-Object { $_.RelativePath -eq $exeName -and $_.SHA256 -eq $ExpectedExeSha256 })) {
    throw 'DEPLOY:ExeIdentityMismatch'
}
Assert-AppStopped
[IO.Directory]::CreateDirectory($fixedRoot) | Out-Null
$lock = $null
try {
    $lockPath = Join-Path $fixedRoot 'runner.lock'
    Assert-NoReparse $lockPath
    try { $lock = [IO.File]::Open($lockPath, 'OpenOrCreate', 'ReadWrite', 'None') }
    catch { throw 'Another fixed-slot test runner holds the lock.' }
    Assert-AppStopped
    $manifest = [pscustomobject]@{ Format = $ownerFormat; Slot = $Slot; Directory = $slotDirectory; SourceCommit = $SourceCommit; ProductVersion = $version; PayloadSha256 = $payload.PayloadSha256; Files = $files }
    Install-Slot $manifest
    Assert-NoReparse $session
    [IO.Directory]::CreateDirectory($session) | Out-Null
    Save-Json (Join-Path $session 'payload-manifest.json') $manifest
    Write-Host "Verified fixed $Slot slot: $slotExe"
    Write-Host "Reports: $session"
    if ($StageOnly) { return }

    $initial = @(Read-TrayRecords)
    Save-Json (Join-Path $session 'tray-before.json') $initial
    $runs = @()
    $firstSlotKeys = $null
    for ($run = 1; $run -le $Repeat; $run++) {
        Assert-AppStopped
        Assert-Payload $files
        $directory = Join-Path $session ('run-{0:D2}' -f $run)
        $images = Join-Path $directory 'images'
        [IO.Directory]::CreateDirectory($images) | Out-Null
        $stdout = Join-Path $directory 'stdout.txt'
        $stderr = Join-Path $directory 'stderr.txt'
        $before = @(Read-TrayRecords)
        Save-Json (Join-Path $directory 'tray-before.json') $before
        $watch = [Diagnostics.Stopwatch]::StartNew()
        $process = $null
        $failure = $null
        $exitCode = $null
        $timedOut = $false
        try {
            $process = Start-Process -FilePath $slotExe -ArgumentList @('--smoke-test', '--report-directory', ('"' + $images + '"')) -WorkingDirectory $slotDirectory -WindowStyle Hidden -PassThru -RedirectStandardOutput $stdout -RedirectStandardError $stderr
            if (-not $process.WaitForExit(180000)) {
                $timedOut = $true
                if ($NoForceStop) { throw 'Smoke timed out after 180 seconds. The test process was left running.' }
                # Only this synthetic smoke child is ours to stop, never an existing app.
                if (-not $process.HasExited) { $process.Kill($true); $process.WaitForExit() }
                throw "Smoke timed out after 180 seconds. Only spawned test PID $($process.Id) was terminated."
            }
            $exitCode = $process.ExitCode
        } catch { $failure = $_.Exception.Message }
        finally { if ($process) { $process.Dispose() }; $watch.Stop() }
        Start-Sleep -Seconds 2 # Observe registry persistence after native tray disposal; not a smoke assertion delay.
        $after = @()
        try { $after = @(Read-TrayRecords) }
        catch { $failure = "Tray snapshot unavailable: $($_.Exception.Message); smoke failure: $failure" }
        Save-Json (Join-Path $directory 'tray-after.json') $after
        $slotKeys = @($after | Where-Object { $_.ExecutablePath -ieq $slotExe } | ForEach-Object Key | Sort-Object)
        if ($run -eq 1) { $firstSlotKeys = @($slotKeys) }
        $beforeKeys = @($before | ForEach-Object Key)
        $newKeys = @($after | Where-Object { $_.Key -notin $beforeKeys } | ForEach-Object Key)
        $growthAfterFirst = @($slotKeys | Where-Object { $_ -notin $firstSlotKeys })
        $passes = if (Test-Path -LiteralPath $stdout) { @(Select-String -LiteralPath $stdout -Pattern '^PASS:').Count } else { 0 }
        if (!$failure -and $exitCode -eq 0 -and
            !(Select-String -LiteralPath $stdout -Pattern '^SMOKE_COMPLETE$' -CaseSensitive -Quiet)) {
            $failure = 'SmokeIncomplete'
        }
        $pngCount = @(Get-ChildItem -LiteralPath $images -File -Filter '*.png' -Recurse).Count
        $runs += [pscustomobject]@{ Run = $run; ExitCode = $exitCode; Failure = $failure; TimedOut = $timedOut; Passes = $passes; PngFiles = $pngCount; Seconds = [Math]::Round($watch.Elapsed.TotalSeconds, 2); TotalTrayRecords = $after.Count; SlotTrayRecords = $slotKeys.Count; NewKeys = $newKeys; AddedSinceFirstRun = $growthAfterFirst }
        $growthStatus = if ($Repeat -eq 1) { 'NotEvaluated' }
            elseif ($failure -or $exitCode -ne 0 -or $passes -eq 0 -or $pngCount -eq 0 -or $slotKeys.Count -eq 0) { 'Indeterminate' }
            elseif ($growthAfterFirst.Count) { 'Failed' }
            elseif ($run -eq $Repeat) { 'Passed' }
            else { 'InProgress' }
        $growthVerification = [pscustomobject]@{ Status = $growthStatus; Comparisons = [Math]::Max(0, $run - 1); RequiredRuns = 2 }
        Save-Json (Join-Path $session 'summary.json') ([pscustomobject]@{ Slot = $Slot; SourceCommit = $SourceCommit; ProductVersion = $version; Repeat = $Repeat; RegistryObservationDelaySeconds = 2; InitialTrayRecords = $initial.Count; TrayGrowthVerification = $growthVerification; Runs = $runs })
        Write-Host "Run $run/$Repeat : exit=$exitCode PASS=$passes PNG=$pngCount slotRecords=$($slotKeys.Count) addedSinceFirst=$($growthAfterFirst.Count)"
        if ($failure -or $exitCode -ne 0 -or $passes -eq 0 -or $pngCount -eq 0) { throw "Smoke failed in $directory; remaining runs were not started. $failure" }
        if ($slotKeys.Count -eq 0) { throw 'No attributable slot tray record was found; no-growth verification is indeterminate.' }
        if ($growthAfterFirst.Count) { throw 'Tray records grew after the first run; inspect the retained snapshots.' }
    }
    if ($Repeat -eq 1) {
        Write-Host 'Smoke passed; tray-history no-growth verification was not evaluated (one run; at least two runs are required).'
    } else {
        Write-Host 'Smoke passed; no additional slot tray keys were observed after the first run.'
    }
} finally {
    if ($lock) { $lock.Dispose() }
}
