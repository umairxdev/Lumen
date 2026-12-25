# Exercise Windows Installer only on a disposable GitHub-hosted Windows runner.
$ErrorActionPreference='Stop'
if ($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted' -or $env:RUNNER_OS -ne 'Windows') {
    throw 'Registration testing is restricted to a clean GitHub-hosted runner. Use ./build.ps1 verify for local extraction tests.'
}
Set-Location (Resolve-Path -LiteralPath "$PSScriptRoot/..")
$env:LIB=''
$profilePath=Join-Path $env:LOCALAPPDATA 'Lumen'
$app=Join-Path $env:LOCALAPPDATA 'Programs\Lumen'
$start=Join-Path ([Environment]::GetFolderPath([Environment+SpecialFolder]::Programs)) 'Lumen.lnk'
$login=Join-Path ([Environment]::GetFolderPath([Environment+SpecialFolder]::Startup)) 'Lumen sign-in.lnk'
$key='HKCU:\Software\Lumen\Installer'
# Per-user MSI products can be registered without a CurrentVersion\Uninstall entry.
$installer=New-Object -ComObject WindowsInstaller.Installer
$upgradeCode=([guid]([xml](Get-Content -Raw -LiteralPath 'installer/Lumen.wxs')).Wix.Package.UpgradeCode).ToString('B').ToUpperInvariant()
if(@($installer.RelatedProducts($upgradeCode)).Count){throw 'This test requires a clean Windows Installer registration.'}
foreach($path in $app,$start,$login,$profilePath,$key){
    if(Test-Path -LiteralPath $path){throw "This test requires a fresh user. $path already exists."}
}
$release=(Resolve-Path -LiteralPath artifacts/release).Path
$manifest=Get-Content -Raw -LiteralPath "$release\files\release.json" | ConvertFrom-Json
$current="$release\files\Lumen-$($manifest.version)-win-x64.msi"
$prior="$release\upgrade-fixture.msi"
# The same payload under an older installer version isolates MSI replacement from app migrations.
& ./scripts/installer.ps1 "$release\app" $prior '0.0.1'
function Invoke-LumenInstaller([string]$package,[string]$label,[string]$operation='/i'){
    $log="$release\$label.log"
    $p=Start-Process msiexec.exe -ArgumentList ('{0} "{1}" /qn /norestart /L*v "{2}"' -f $operation,$package,$log) -WindowStyle Hidden -Wait -PassThru
    if($p.ExitCode){
        Get-Content -LiteralPath $log -Tail 24
        throw "msiexec failed in $label with $($p.ExitCode)"
    }
}
function Test-LumenRegistration([string]$version){
    if(!(Test-Path -LiteralPath "$app\Lumen.exe") -or !(Test-Path -LiteralPath $start)){throw 'Missing executable or Start shortcut.'}
    $link=(New-Object -ComObject WScript.Shell).CreateShortcut($start)
    if($link.TargetPath -ne "$app\Lumen.exe" -or $link.Arguments){throw 'Unexpected Start shortcut target.'}
    $registration=@($installer.RelatedProducts($upgradeCode))
    if($registration.Count -ne 1 -or $installer.ProductInfo($registration[0],'AssignmentType') -ne '0' -or
       $installer.ProductInfo($registration[0],'VersionString') -ne $version){
        throw "Expected one per-user Lumen registration at version $version."
    }
}
$installed=$null
try {
    Invoke-LumenInstaller $prior 'install'
    $installed=$prior
    Test-LumenRegistration '0.0.1'
    $shortcut=(New-Object -ComObject WScript.Shell).CreateShortcut($login)
    if($shortcut.TargetPath -ne "$app\Lumen.exe" -or $shortcut.Arguments -cne '--hidden'){throw 'Missing or incorrect tray startup shortcut.'}
    # Simulate switching off automatic startup before the upgrade.
    Remove-Item -LiteralPath $login
    New-ItemProperty -LiteralPath 'HKCU:\Software\Lumen' -Name StartupDisabled -PropertyType DWord -Value 1 | Out-Null
    [void][IO.Directory]::CreateDirectory($profilePath)
    $marker=[Guid]::NewGuid().ToString('N')
    [IO.File]::WriteAllText("$profilePath\fixture.txt",$marker)
    Invoke-LumenInstaller $current 'upgrade'
    $installed=$current
    Test-LumenRegistration $manifest.version
    if(Test-Path -LiteralPath $login){throw 'Upgrade reset the startup preference.'}
    Remove-ItemProperty -LiteralPath 'HKCU:\Software\Lumen' -Name StartupDisabled
    $shortcut.Save()
    if([IO.File]::ReadAllText("$profilePath\fixture.txt") -cne $marker){throw 'The upgrade changed user data.'}
    $env:LUMEN_TEST_HOME=(New-Item -ItemType Directory "$release\installed-profile").FullName
    & ./scripts/isolated.ps1 "$app\Lumen.exe" '--smoke'
    if(!(Select-String -Quiet -LiteralPath "$env:LUMEN_TEST_HOME\smoke.txt" -SimpleMatch 'PASS no capture on a clean install')){throw 'Incomplete installed startup check.'}
} finally {
    if($installed){Invoke-LumenInstaller $installed 'remove' '/x'}
}
if(@($installer.RelatedProducts($upgradeCode)).Count){throw 'Uninstall left a registered Lumen product.'}
foreach($path in $app,$start,$login,$key){
    if(Test-Path -LiteralPath $path){throw "Uninstall left $path"}
}
if([IO.File]::ReadAllText("$profilePath\fixture.txt") -cne $marker){throw 'Uninstall changed user data.'}
Write-Host 'PASS registration, version replacement, installed offline launch, uninstall and data preservation'
