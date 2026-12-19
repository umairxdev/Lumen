# Use a stable entry order, forward slashes and a constant UTC timestamp.
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
function New-LumenArchive([string]$source,[string]$destination) {
    $root=(Resolve-Path -LiteralPath $source).Path.TrimEnd('\')+'\'
    [string[]]$files=@(Get-ChildItem -LiteralPath $root -File -Recurse -Force | ForEach-Object { $_.FullName.Substring($root.Length) })
    [Array]::Sort($files,[StringComparer]::Ordinal)
    $archive=[IO.Compression.ZipFile]::Open($destination,[IO.Compression.ZipArchiveMode]::Create)
    $date=[DateTimeOffset]::new(2000,1,1,0,0,0,[TimeSpan]::Zero)
    try {
        foreach($file in $files){
            $entry=$archive.CreateEntry($file.Replace('\','/'),[IO.Compression.CompressionLevel]::Optimal)
            $entry.LastWriteTime=$date
            $entry.ExternalAttributes=0
            $content=$entry.Open()
            try {
                $read=[IO.File]::OpenRead($root+$file)
                try {$read.CopyTo($content)} finally {$read.Dispose()}
            } finally {$content.Dispose()}
        }
    } finally {$archive.Dispose()}
}
