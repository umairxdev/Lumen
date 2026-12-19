param(
    [Parameter(Mandatory=$true)][string]$payload,
    [Parameter(Mandatory=$true)][string]$destination,
    [Parameter(Mandatory=$true)][ValidatePattern('^\d+\.\d+\.\d+$')][string]$version
)
$ErrorActionPreference='Stop'
$root=(Resolve-Path -LiteralPath $payload).Path.TrimEnd('\')
$dest=[IO.Path]::GetFullPath($destination)
$wix=Join-Path $PSScriptRoot '..\.tools\wix\wix.exe'
if(!(Test-Path -LiteralPath $wix)){
    $wix=(Get-Command wix.exe -ErrorAction SilentlyContinue).Source
}
if(!$wix -or (& $wix --version) -notmatch '^5\.0\.2(\+|$)'){throw 'Install WiX 5.0.2 as described in docs/RELEASE.md.'}
if(!(Test-Path -LiteralPath (Join-Path $root 'Lumen.exe'))){throw 'The portable folder is incomplete.'}
$work=Join-Path $PSScriptRoot ("..\artifacts\msi-"+[Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
$work=(Resolve-Path -LiteralPath $work).Path
$hash=[Security.Cryptography.SHA256]::Create()
function Get-LumenIdentifier([string]$name) {
    $bytes=$hash.ComputeHash([Text.Encoding]::UTF8.GetBytes("Lumen|win-x64|"+$name.ToLowerInvariant()))
    return [Guid]::new([byte[]]$bytes[0..15]).ToString('N')
}
# One component per directory. Its HKCU key path and identity survive payload changes.
$paths=@{''='INSTALLFOLDER'}
$tree=[Text.StringBuilder]::new()
$group=[Text.StringBuilder]::new()
$nodes=@((Get-Item -LiteralPath $root)) + @(Get-ChildItem -LiteralPath $root -Directory -Recurse | Sort-Object FullName)
foreach($node in $nodes) {
    $rel=$node.FullName.Substring($root.Length).TrimStart('\')
    $identity=Get-LumenIdentifier $rel
    if($rel) {
        $paths[$rel]='d'+$identity
        $parent=$paths[[IO.Path]::GetDirectoryName($rel)]
        $name=[Security.SecurityElement]::Escape($node.Name)
        [void]$tree.AppendLine(('<DirectoryRef Id="{0}"><Directory Id="{1}" Name="{2}" /></DirectoryRef>' -f $parent,$paths[$rel],$name))
    }
    [void]$group.AppendLine(('<Component Id="c{0}" Guid="{1}" Directory="{2}">' -f $identity,([Guid]$identity),$paths[$rel]))
    [void]$group.AppendLine(('<RegistryValue Root="HKCU" Key="Software\Lumen\Installer" Name="{0}" Type="integer" Value="1" KeyPath="yes" />' -f $identity))
    [void]$group.AppendLine(('<RemoveFolder Id="r{0}" On="uninstall" />' -f $identity))
    foreach($item in (Get-ChildItem -LiteralPath $node.FullName -File -Force | Sort-Object Name)) {
        $id=Get-LumenIdentifier ($item.FullName.Substring($root.Length))
        [void]$group.AppendLine(('<File Id="f{0}" Source="{1}" />' -f $id,[Security.SecurityElement]::Escape($item.FullName)))
    }
    [void]$group.AppendLine('</Component>')
}
$hash.Dispose()
$fragment='<Wix xmlns="http://wixtoolset.org/schemas/v4/wxs"><Fragment>'+$tree.ToString()+'<ComponentGroup Id="Payload">'+$group.ToString()+'</ComponentGroup></Fragment></Wix>'
$path=Join-Path $work 'Payload.wxs'
[IO.File]::WriteAllText($path,$fragment)
& $wix build -arch x64 -d "ProductVersion=$version" -pdbtype none -intermediatefolder $work -o $dest installer/Lumen.wxs $path
if($LASTEXITCODE -or !(Test-Path -LiteralPath $dest)){throw "WiX failed. See $work"}
Get-FileHash -LiteralPath $dest
