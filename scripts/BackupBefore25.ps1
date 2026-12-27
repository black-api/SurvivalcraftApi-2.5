[CmdletBinding()]
param([Parameter(Mandatory)][string] $GameDirectory)

$ErrorActionPreference = 'Stop'
$game = Get-Item -LiteralPath $GameDirectory
if (!$game.PSIsContainer -or !(Test-Path -LiteralPath (Join-Path $game.FullName 'Survivalcraft.dll') -PathType Leaf)) {
    throw 'Select the desktop game directory that contains Survivalcraft.dll.'
}
# Only copy the original game data. Do not follow links to external folders or include previous backups.
function Copy-GameDataItem([System.IO.FileSystemInfo] $Item, [string] $Destination) {
    if ($Item.Attributes -band [System.IO.FileAttributes]::ReparsePoint) {
        throw "Cannot back up linked path $($Item.FullName)"
    }
    if ($Item -is [System.IO.DirectoryInfo]) {
        [void][System.IO.Directory]::CreateDirectory($Destination)
        foreach ($child in $Item.EnumerateFileSystemInfos()) {
            Copy-GameDataItem $child (Join-Path $Destination $child.Name)
        }
    } else {
        [void]$Item.CopyTo($Destination, $false)
        if ((Get-FileHash -LiteralPath $Item.FullName).Hash -ne (Get-FileHash -LiteralPath $Destination).Hash) {
            throw "Backup verification failed for $($Item.FullName)"
        }
    }
}
$backup = Join-Path $game.FullName ('Before25-' + [DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss') + '-' + [guid]::NewGuid().ToString('N'))
$partial = "$backup.partial"
foreach ($name in 'Mods','doc','ProcessModLists') {
    $source = Join-Path $game.FullName $name
    if (Test-Path -LiteralPath $source) {
        Copy-GameDataItem (Get-Item -LiteralPath $source -Force) (Join-Path $partial $name)
    }
}
if (!(Test-Path -LiteralPath $partial)) {
    throw 'No desktop game data found in this directory.'
}
[System.IO.Directory]::Move($partial, $backup)
Write-Output $backup
