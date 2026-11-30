#requires -Version 7.0
[CmdletBinding()]
param([Parameter(Mandatory)][string]$CandidatePath)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
Add-Type -AssemblyName System.Reflection.Metadata

# .NET 6+ bundles use a 64-bit manifest offset immediately before this signature.
# https://github.com/dotnet/runtime/blob/v10.0.15/src/installer/managed/Microsoft.NET.HostModel/Bundle/Bundler.cs
$signature = '8B-12-02-B9-6A-61-20-38-72-7B-93-02-14-D7-A0-32-13-F5-B9-E6-EF-AE-33-18-EE-3B-2D-CE-24-B3-6A-AE'
$assemblyName = 'AI Burger Clock.dll'
$candidate = Get-Item -LiteralPath $CandidatePath
$stream = [IO.File]::OpenRead($candidate.FullName)
$reader = [IO.BinaryReader]::new($stream)
try {
    $appHost = [Reflection.PortableExecutable.PEReader]::new($stream, [Reflection.PortableExecutable.PEStreamOptions]::LeaveOpen)
    try { $sections = $appHost.PEHeaders.SectionHeaders }
    finally { $appHost.Dispose() }

    $manifest = 0
    foreach ($section in $sections) {
        $stream.Position = $section.PointerToRawData
        $hex = [BitConverter]::ToString($reader.ReadBytes($section.SizeOfRawData))
        $match = $hex.IndexOf($signature, [StringComparison]::Ordinal)
        if ($match -ge 24 -and $match % 3 -eq 0) {
            $stream.Position = $section.PointerToRawData + [int]($match / 3) - 8
            $manifest = $reader.ReadInt64()
            break
        }
    }
    if ($manifest -le $stream.Position -or $manifest -ge $stream.Length) { throw 'The EXE has no valid .NET bundle manifest.' }

    $stream.Position = $manifest
    $major = $reader.ReadUInt32()
    $minor = $reader.ReadUInt32()
    $count = $reader.ReadInt32()
    if ($major -ne 6 -or $minor -ne 0 -or $count -le 0) { throw 'Unsupported .NET bundle manifest.' }
    $null = $reader.ReadString() # Bundle ID
    $stream.Position += 40 # Locations and sizes of the JSON entries, plus flags.
    if ($count -gt ($stream.Length - $stream.Position) / 26) { throw 'Invalid bundle entry count.' }

    $image = $null
    for ($i = 0; $i -lt $count; $i++) {
        $offset = $reader.ReadInt64()
        $size = $reader.ReadInt64()
        $compressed = $reader.ReadInt64()
        $type = $reader.ReadByte()
        if ($reader.ReadString() -cne $assemblyName) { continue }
        $stored = if ($compressed -eq 0) { $size } else { $compressed }
        if ($type -ne 1 -or $offset -le 0 -or $size -le 0 -or $size -gt [int]::MaxValue -or
            $stored -le 0 -or $stored -gt [int]::MaxValue -or $offset -gt $manifest - $stored) {
            throw 'Invalid bundled application assembly entry.'
        }
        $stream.Position = $offset
        if ($compressed -eq 0) {
            $image = [IO.MemoryStream]::new($reader.ReadBytes([int]$size), $false)
        } else {
            $packed = [IO.MemoryStream]::new($reader.ReadBytes([int]$compressed), $false)
            $inflater = [IO.Compression.DeflateStream]::new($packed, [IO.Compression.CompressionMode]::Decompress)
            $image = [IO.MemoryStream]::new()
            try { $inflater.CopyTo($image) }
            finally { $inflater.Dispose() }
            $image.Position = 0
        }
        if ($image.Length -ne $size) { $image.Dispose(); throw 'Bundled application assembly length does not match its manifest.' }
        break
    }
    if ($null -eq $image) { throw 'The bundle does not contain the application assembly.' }

    $app = [Reflection.PortableExecutable.PEReader]::new($image)
    try {
        $embedded = $app.ReadDebugDirectory() | Where-Object Type -eq EmbeddedPortablePdb | Select-Object -First 1
        if ($null -ne $embedded) {
            $pdb = $app.ReadEmbeddedPortablePdbDebugDirectoryData($embedded)
            $pdb.Dispose()
        }
    } finally { $app.Dispose() }
    $stream.Position = 0
    $hash = (Get-FileHash -InputStream $stream -Algorithm SHA256).Hash
} finally { $reader.Dispose() }

[pscustomobject]@{
    FileVersion = $candidate.VersionInfo.FileVersion
    SHA256 = $hash
    Assembly = $assemblyName
    EmbeddedPdb = $null -ne $embedded
    EmbeddedPdbBytes = $(if ($null -ne $embedded) { $embedded.DataSize } else { 0 })
} | ConvertTo-Json -Compress
if ($null -eq $embedded) { exit 1 }
