#requires -Version 7.0
# Shared by the request preparer and the fixed-slot runner. Hash the same file list that is staged.
function Assert-NoReparse([string]$Path) {
    $cursor = [IO.Path]::GetFullPath($Path)
    while ($cursor) {
        if (Test-Path -LiteralPath $cursor) {
            $item = Get-Item -LiteralPath $cursor -Force
            if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Reparse point refused: $cursor" }
        }
        $parent = [IO.Directory]::GetParent($cursor)
        $cursor = if ($parent) { $parent.FullName } else { $null }
    }
}

function Assert-RuntimePath([string]$RelativePath) {
    $extension = [IO.Path]::GetExtension($RelativePath)
    if ($extension -notin @('.exe', '.dll', '.json', '.pdb', '.xml') -or
        ($extension -ieq '.json' -and $RelativePath -notin @('AI Burger Clock.deps.json', 'AI Burger Clock.runtimeconfig.json'))) {
        throw "Non-runtime file refused in payload: $RelativePath"
    }
}

function Get-WindowsSmokePayload([string]$Directory) {
    $sourceDirectoryPath = (Resolve-Path -LiteralPath $Directory).Path
    Assert-NoReparse $sourceDirectoryPath
    $sourceItems = @(Get-ChildItem -LiteralPath $sourceDirectoryPath -Force -Recurse)
    $files = @(foreach ($item in $sourceItems) {
        Assert-NoReparse $item.FullName
        if ($item.PSIsContainer) { continue }
        $relativePath = [IO.Path]::GetRelativePath($sourceDirectoryPath, $item.FullName)
        Assert-RuntimePath $relativePath
        [pscustomobject]@{
            RelativePath = $relativePath
            Length = $item.Length
            SHA256 = (Get-FileHash -LiteralPath $item.FullName -Algorithm SHA256).Hash
        }
    })
    [pscustomobject]@{
        Files = $files
        PayloadSha256 = Get-WindowsSmokePayloadHash $files
    }
}

function Get-WindowsSmokePayloadHash($Files) {
    # Windows filenames cannot contain LF. Ordinal sorting avoids locale and enumeration differences.
    [string[]]$rows = @(foreach ($file in $Files) { $file.SHA256 + ' ' + $file.RelativePath })
    [Array]::Sort($rows, [StringComparer]::Ordinal)
    $bytes = [Text.Encoding]::UTF8.GetBytes(($rows -join "`n"))
    [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($bytes))
}
