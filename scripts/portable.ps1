param([ValidateSet('win-x64','win-arm64')]$rid='win-x64',[string]$output="artifacts/Lumen-$rid")
$ErrorActionPreference='Stop'
$homeDir=(Resolve-Path -LiteralPath "$PSScriptRoot/..").Path
if((Test-Path -LiteralPath $output) -and (Get-ChildItem -LiteralPath $output -Force | Select-Object -First 1)){
    throw 'Please use an empty output directory. Existing files would make the build unreliable.'
}
$publish=@('-c','Release','-r',$rid,'--self-contained','true','-p:DebugType=None','-p:DebugSymbols=false','-p:UseAppHost=true','-p:ContinuousIntegrationBuild=true')
Invoke-Sdk publish src/Desktop @publish -o $output
$output=(Resolve-Path -LiteralPath $output).Path
# Workers run out of process. Reuse the desktop runtime only when the files match byte for byte.
$stage=Join-Path $homeDir ("artifacts\workers-"+[Guid]::NewGuid().ToString('N'))
try {
    foreach($id in 'Media','Browser'){
        $workerDir=Join-Path $stage $id
        Invoke-Sdk publish "src/$id" @publish -o $workerDir
        foreach($item in (Get-ChildItem -LiteralPath $workerDir -File -Recurse -Force)){
            $target=Join-Path $output $item.FullName.Substring($workerDir.Length+1)
            if(Test-Path -LiteralPath $target){
                if($item.Length -ne (Get-Item -LiteralPath $target).Length -or
                    (Get-FileHash -LiteralPath $item.FullName).Hash -ne (Get-FileHash -LiteralPath $target).Hash){
                    throw "Incompatible runtime files in $id and Desktop at $target"
                }
            } else {
                [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target)) | Out-Null
                Copy-Item -LiteralPath $item.FullName -Destination $target
            }
        }
    }
} finally {
    $parent=Join-Path $homeDir 'artifacts'
    if((Test-Path -LiteralPath $stage) -and (Resolve-Path -LiteralPath $stage).Path -eq $stage -and
        (Split-Path -Parent $stage) -eq $parent -and (Split-Path -Leaf $stage) -match '^workers-[0-9a-f]{32}$'){
        Remove-Item -LiteralPath $stage -Recurse -Force
    }
}
foreach($file in 'Lumen.exe','Lumen.Media.exe','Lumen.Browser.exe','WinRT.Runtime.dll','zxing.dll','e_sqlite3.dll','coreclr.dll'){
    if(!(Test-Path -LiteralPath (Join-Path $output $file) -PathType Leaf)){throw "Required package file missing: $file"}
}
if(Test-Path -LiteralPath "$output/Microsoft.Windows.SDK.NET.dll"){throw 'Unexpected prebuilt SDK projection.'}
Copy-Item -LiteralPath LICENSE,THIRD-PARTY-NOTICES.md,README.md,CONTRIBUTING.md -Destination $output
$manual=New-Item -ItemType Directory -Path (Join-Path $output 'docs')
$images=New-Item -ItemType Directory -Path (Join-Path $manual.FullName 'screenshots')
foreach($guide in 'README','RELEASE','PRIVACY','NOTES','CLIPBOARD','DEVELOPER','LANGUAGE','AI-TOOLS','TRANSFER','EXTENSIONS'){
    Copy-Item -LiteralPath "docs/$guide.md" -Destination $manual.FullName
}
foreach($image in 'Widgets','Notes-Glacier','Clipboard-Glacier','Notes-Outline','SnapWindow','Link-Kit','AI-Extension','Graphite','Porcelain','Settings','Notes-Replace','Notes-Collapsed','Clipboard-Types','Clipboard-Transform','Clipboard-Storage','Clipboard-Filters','Clipboard-Images','Developer-JSON','ImportPreview'){
    Copy-Item -LiteralPath "docs/screenshots/$image.png" -Destination $images.FullName
}
foreach($source in 'hello/lumen.json','hello/cases.ps1','hello/greet.ps1','linkkit/lumen.json','linkkit/clean.ps1','template/lumen.json','template/main.py'){
    $target=Join-Path $output "extensions/$source"
    [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target)) | Out-Null
    Copy-Item -LiteralPath "extensions/$source" -Destination $target
}
$guides=@("$output/README.md","$output/CONTRIBUTING.md") + @(Get-ChildItem -LiteralPath $manual.FullName -Filter '*.md' -File | ForEach-Object { $_.FullName })
foreach($guide in $guides){
    foreach($link in [regex]::Matches([IO.File]::ReadAllText($guide),'\]\((?!https?://)([^)#]+)')){
        $path=[IO.Path]::GetFullPath((Join-Path (Split-Path -Parent $guide) $link.Groups[1].Value))
        if(!$path.StartsWith($output+'\',[StringComparison]::OrdinalIgnoreCase) -or !(Test-Path -LiteralPath $path)){
            throw "Missing local documentation link in $guide -> $path"
        }
    }
}
Copy-Item -LiteralPath third-party -Destination $output -Recurse
Copy-Item -LiteralPath browser -Destination $output -Recurse
& "$PSScriptRoot/examples.ps1" "$output/Examples" | Out-Null
$files=Get-ChildItem -LiteralPath $output -File -Recurse
Write-Host ("{0} files, {1:n1} MiB at {2}" -f $files.Count,(($files | Measure-Object Length -Sum).Sum/1MB),$output)
