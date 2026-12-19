param([ValidateSet('Chrome','Edge','Brave')]$Browser='Edge',[string]$ExtensionId,[string]$HostFile="$PSScriptRoot\..\Lumen.Browser.exe",[switch]$Remove)
$ErrorActionPreference='Stop'
$vendors=@{Chrome='Google\Chrome';Edge='Microsoft\Edge';Brave='BraveSoftware\Brave-Browser'}
$key="HKCU:\Software\$($vendors[$Browser])\NativeMessagingHosts\org.lumen.companion"
$file=Join-Path $env:LOCALAPPDATA "Lumen\browser-$Browser.json"
if($Remove){
 if((Test-Path $key) -and ((Get-Item $key).GetValue('') -eq $file)){Remove-Item -LiteralPath $key}
 if(Test-Path $file){Remove-Item -LiteralPath $file}
 return
}
if($ExtensionId -cnotmatch '^[a-p]{32}$'){throw 'Enter the extension ID shown on the extensions page.'}
$exe=(Resolve-Path -LiteralPath $HostFile).Path
$manifest=@{name='org.lumen.companion';description='Local Lumen browser host';type='stdio';path=$exe;allowed_origins=@("chrome-extension://$ExtensionId/")}
New-Item -ItemType Directory -Force (Split-Path $file) | Out-Null
[IO.File]::WriteAllText($file,($manifest|ConvertTo-Json))
New-Item -Path $key -Force | Out-Null
Set-Item -Path $key -Value $file
