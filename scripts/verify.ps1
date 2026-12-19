# Local builds only. This expands the MSI with /a and does not register an application.
param([string]$destination='artifacts/release')
$ErrorActionPreference='Stop'
$folder=(Resolve-Path -LiteralPath $destination).Path
$files=Join-Path $folder 'files'
$work=(New-Item -ItemType Directory -Path (Join-Path $folder ('verify-'+[Guid]::NewGuid().ToString('N').Substring(0,8)))).FullName
Invoke-Sdk run --no-build -c Release --project tests -- verify-release $files
$manifest=Get-Content -Raw -Encoding UTF8 -LiteralPath "$files\release.json" | ConvertFrom-Json
$stem="Lumen-$($manifest.version)-win-x64"
$msi="$files\$stem.msi"
$zip="$files\$stem.zip"
$checksums=Get-Content -LiteralPath "$files\SHA256SUMS.txt"
if($checksums.Count -ne 3){throw 'Expected three SHA256SUMS entries.'}
foreach($file in $msi,$zip,"$files\release.json"){
    $sha=(Get-FileHash -Algorithm SHA256 -LiteralPath $file).Hash.ToLowerInvariant()
    if($checksums -cnotcontains "$sha  $([IO.Path]::GetFileName($file))"){throw "Checksum list mismatch for $file"}
}
function Get-LumenMsiRows([string]$table){
    $view=$db.OpenView("SELECT * FROM $table")
    try {
        [void]$view.Execute()
        while($row=$view.Fetch()){
            $cells=@()
            $number=$row.GetType().InvokeMember("FieldCount","GetProperty",$null,$row,$null)
            for($column=1;$column -le $number;$column++){$cells+=$row.StringData([int]$column)}
            ,$cells
        }
    } finally {[void]$view.Close()}
}
function Test-LumenMsi {
    $installer=New-Object -ComObject WindowsInstaller.Installer
    $db=$installer.OpenDatabase($msi,0)
    $properties=@{}
    foreach($row in (Get-LumenMsiRows 'Property')){$properties[$row[0]]=$row[1]}
    if($properties.ALLUSERS -or $properties.ProductName -cne 'Lumen' -or
        $properties.ProductVersion -ne $manifest.version -or
        $properties.UpgradeCode -ne '{5B98166D-F1B4-4852-A7D6-8782B0F20B41}'){throw 'Invalid per-user installer properties.'}
    $dirs=@{}
    foreach($row in (Get-LumenMsiRows 'Directory')){$dirs[$row[0]]=$row[1]}
    if($dirs.INSTALLFOLDER -ne 'UserPrograms' -or $dirs.UserPrograms -ne 'LocalAppDataFolder'){throw 'Installer location mismatch.'}
    $shortcuts=@(Get-LumenMsiRows 'Shortcut')
    if($shortcuts.Count -ne 1 -or $shortcuts[0][1] -ne 'ProgramMenuFolder' -or $shortcuts[0][4] -ne '[INSTALLFOLDER]Lumen.exe'){throw 'Start shortcut missing.'}
    $sequence=@{}
    foreach($row in (Get-LumenMsiRows 'InstallExecuteSequence')){$sequence[$row[0]]=$row}
    $remove=[int]$sequence.RemoveExistingProducts[2]
    if($remove -le [int]$sequence.InstallInitialize[2] -or $remove -ge [int]$sequence.InstallFiles[2]){throw 'Upgrade sequence cannot roll back safely.'}
    if($sequence.SetCleanupLogin[1] -ne 'REMOVE~="ALL" AND NOT UPGRADINGPRODUCTCODE'){throw 'Sign-in shortcut upgrade condition changed.'}
    $actions=@(Get-LumenMsiRows 'CustomAction')
    if($actions.Count -ne 1 -or $actions[0][1] -ne '51' -or $actions[0][2] -ne 'CleanupLogin' -or $actions[0][3] -ne '[StartupFolder]'){
        throw 'Unexpected MSI custom action.'
    }
    foreach($row in (Get-LumenMsiRows 'Registry')){
        if($row[1] -ne '1' -or $row[2] -ne 'Software\Lumen\Installer'){throw 'Unexpected registry write.'}
    }
    $fileCount=@(Get-LumenMsiRows 'File').Count
    if($fileCount -ne @(Get-ChildItem -LiteralPath "$folder\app" -File -Force -Recurse).Count){throw 'MSI file count differs.'}
    Write-Host "PASS per-user MSI, Start shortcut, upgrade and cleanup tables, $fileCount files"
}
Test-LumenMsi
Add-Type -AssemblyName System.IO.Compression.FileSystem
[IO.Compression.ZipFile]::ExtractToDirectory($zip,"$work\zip")
$admin="$work\image"
$log="$work\extract.log"
$process=Start-Process msiexec.exe -ArgumentList ('/a "{0}" /qn /norestart TARGETDIR="{1}" /L*v "{2}"' -f $msi,$admin,$log) -PassThru -WindowStyle Hidden -Wait
if($process.ExitCode){throw "Administrative extraction failed ($($process.ExitCode)). See $log"}
$apps=@(Get-ChildItem -LiteralPath $admin -Filter 'Lumen.exe' -File -Recurse)
if($apps.Count -ne 1){throw 'Installer did not extract a single executable root.'}
function Get-LumenHashes([string]$path) {
    $result=@{}
    foreach($item in (Get-ChildItem -LiteralPath $path -Recurse -File -Force)){
        $relative=$item.FullName.Substring($path.Length+1)
        $result[$relative]=(Get-FileHash -LiteralPath $item.FullName).Hash
    }
    return $result
}
$expected=Get-LumenHashes "$folder\app"
$previousHome=$env:LUMEN_TEST_HOME
try{
    foreach($kind in 'zip','msi'){
        $root=if($kind -eq 'zip'){"$work\zip"}else{$apps[0].Directory.FullName}
        $actual=Get-LumenHashes $root
        if($expected.Count -ne $actual.Count){throw "$kind has unexpected files."}
        foreach($key in $expected.Keys){
            if($actual[$key] -ne $expected[$key]){throw "Payload mismatch in $kind for $key"}
        }
        Write-Host "PASS $kind content matches all $($expected.Count) published files"
        $env:LUMEN_TEST_HOME=(New-Item -ItemType Directory -Path "$work\profile-$kind").FullName
        $flags=if($kind -eq 'zip'){'--smoke --safe-mode'}else{'--smoke'}
        & "$PSScriptRoot/isolated.ps1" "$root\Lumen.exe" $flags
        $smoke=Get-Content -LiteralPath "$env:LUMEN_TEST_HOME\smoke.txt" -Encoding UTF8
        if($smoke -match '^FAIL' -or $smoke -notcontains 'PASS no capture on a clean install'){throw "Incomplete smoke for $kind"}
        Write-Host "PASS $kind isolated offline start, $($smoke.Count) smoke checks"
    }
} finally { $env:LUMEN_TEST_HOME=$previousHome }
Write-Host "Verification logs and isolated test profiles are under $work"
