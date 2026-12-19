param([string]$destination='artifacts/extensions')
$ErrorActionPreference='Stop'
. "$PSScriptRoot/zip.ps1"
New-Item -ItemType Directory -Force -Path $destination | Out-Null
foreach($folder in 'hello','linkkit','game','template'){
    $path=Join-Path (Resolve-Path -LiteralPath $destination) "$folder.lumenx"
    $source=Join-Path (Resolve-Path -LiteralPath "$PSScriptRoot/../extensions") $folder
    if(Test-Path -LiteralPath $path){Remove-Item -LiteralPath $path}
    New-LumenArchive $source $path
    Get-FileHash -LiteralPath $path
}
