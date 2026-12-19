param([string]$destination='artifacts/release')
$ErrorActionPreference='Stop'
. "$PSScriptRoot/zip.ps1"
if((Test-Path -LiteralPath $destination) -and (Get-ChildItem -LiteralPath $destination -Force | Select-Object -First 1)){
    throw 'Choose an empty destination. Use ./build.ps1 package -Options artifacts/another-build'
}
$version=([xml](Get-Content -Raw -LiteralPath Directory.Build.props)).Project.PropertyGroup.Version
if($version -notmatch '^\d+\.\d+\.\d+$'){throw 'Use a three-part release version.'}
$folder=(New-Item -ItemType Directory -Force -Path $destination).FullName
$app=Join-Path $folder 'app'
$files=(New-Item -ItemType Directory -Path "$folder\files").FullName
& "$PSScriptRoot/portable.ps1" win-x64 $app
$stem="Lumen-$version-win-x64"
$zip="$files\$stem.zip"
$msi="$files\$stem.msi"
New-LumenArchive $app $zip
& "$PSScriptRoot/installer.ps1" $app $msi $version | Out-Null
$manifest=[ordered]@{schema=1;app='Lumen';version="$version";architecture='win-x64';files=@()}
$checksums=@()
foreach($file in $zip,$msi){
    $item=Get-Item -LiteralPath $file
    $sha=(Get-FileHash -Algorithm SHA256 -LiteralPath $file).Hash.ToLowerInvariant()
    $checksums+="$sha  $($item.Name)"
    $manifest.files+=[ordered]@{name=$item.Name;bytes=$item.Length;sha256=$sha}
}
$utf8=[Text.UTF8Encoding]::new($false)
[IO.File]::WriteAllText("$files\release.json",($manifest|ConvertTo-Json -Compress -Depth 5),$utf8)
$checksums+=(Get-FileHash -Algorithm SHA256 -LiteralPath "$files\release.json").Hash.ToLowerInvariant()+'  release.json'
[IO.File]::WriteAllText("$files\SHA256SUMS.txt",($checksums -join [char]10)+[char]10,$utf8)
Invoke-Sdk run --no-build -c Release --project tests -- verify-release $files
Write-Host "Unsigned Windows x64 preview created at $files"
Get-ChildItem -LiteralPath $files -File | Select-Object Name,Length
