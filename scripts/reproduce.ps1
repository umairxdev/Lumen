# Compare a staged portable ZIP with a second build from a different path and clean obj/bin.
param([string]$destination='artifacts/release')
$ErrorActionPreference='Stop'
$release=(Resolve-Path -LiteralPath $destination).Path
$info=Get-Content -Raw -Encoding UTF8 -LiteralPath "$release/files/release.json" | ConvertFrom-Json
$zip="Lumen-$($info.version)-win-x64.zip"
$original=(Get-FileHash -LiteralPath "$release/files/$zip" -Algorithm SHA256).Hash
if(@($info.files | Where-Object { $_.name -ceq $zip -and $_.sha256 -eq $original }).Count -ne 1){
    throw 'The reference ZIP is missing from release.json or does not match it.'
}
$repo=(Resolve-Path -LiteralPath "$PSScriptRoot/..").Path
$stage=(New-Item -ItemType Directory -Path (Join-Path "$repo/artifacts" ('repro-'+[guid]::NewGuid().ToString('N').Substring(0,10)))).FullName
Write-Host "Independent sources and output in $stage"
foreach($file in 'Directory.Build.props','global.json','Lumen.slnx','build.ps1','LICENSE','README.md','CONTRIBUTING.md','THIRD-PARTY-NOTICES.md'){
    Copy-Item -LiteralPath (Join-Path $repo $file) -Destination $stage
}
foreach($tree in 'src','tests','browser','extensions','scripts','workers','third-party','docs','installer'){
    foreach($file in Get-ChildItem -LiteralPath (Join-Path $repo $tree) -File -Recurse){
        $relative=$file.FullName.Substring($repo.Length+1)
        if($relative -match '\\(bin|obj|__pycache__|node_modules)\\|\.user$|_[a-z0-9]+_wpftmp\.csproj$'){continue}
        $target=Join-Path $stage $relative
        [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target)) | Out-Null
        Copy-Item -LiteralPath $file.FullName -Destination $target
    }
}
Push-Location -LiteralPath $stage
try{
    & ./build.ps1 restore
    & ./build.ps1 portable -Options win-x64,artifacts/repeat
    . ./scripts/zip.ps1
    New-LumenArchive "$stage\artifacts\repeat" "$stage\artifacts\$zip"
    $actual=(Get-FileHash -Algorithm SHA256 -LiteralPath "$stage\artifacts\$zip").Hash
    if($original -ne $actual){
        function Get-LumenFileList([string]$root){
            foreach($file in Get-ChildItem -LiteralPath $root -File -Recurse -Force){
                (Get-FileHash -LiteralPath $file.FullName).Hash+' '+$file.FullName.Substring($root.Length+1)
            }
        }
        Compare-Object @(Get-LumenFileList "$release\app") @(Get-LumenFileList "$stage\artifacts\repeat") |
            ForEach-Object {Write-Host "$($_.SideIndicator) $($_.InputObject)"}
        throw "Independent ZIP differs: $original vs $actual"
    }
    Write-Host "PASS independent clean build has matching portable ZIP SHA-256 $actual"
} finally { Pop-Location }
