param([ValidateSet('build','test','run','restore','demo','gallery','probe','matrix','bench','examples','package','portable','verify','reproduce')] [string]$Task='build',
    [string[]]$Options=@())
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
$env:DOTNET_NOLOGO='1'
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE='false'
$env:LIB=''
if(Test-Path .tools/dotnet/dotnet.exe){
    $env:DOTNET_ROOT=(Resolve-Path .tools/dotnet).Path
    $env:PATH="$env:DOTNET_ROOT;$env:PATH"
}
function Invoke-Sdk {
    & dotnet @args
    if($LASTEXITCODE){throw "dotnet $args failed with exit $LASTEXITCODE"}
}
if ($Task -eq 'restore'){Invoke-Sdk restore Lumen.slnx --locked-mode; return}
Invoke-Sdk build src/Media -c Release
Invoke-Sdk build Lumen.slnx -c Release
$exe='src/Desktop/bin/Release/net10.0-windows/Lumen.exe'
if($Task -in 'build','run','gallery','test'){
    & ./scripts/examples.ps1 "$(Split-Path -Parent $exe)/Examples" | Out-Null
}
switch ($Task){
    'run' {Start-Process $exe}
    'test' {Invoke-Sdk run --no-build -c Release --project tests -- @Options}
    'gallery' {
        $oldHome=$env:LUMEN_TEST_HOME
        $env:LUMEN_TEST_HOME=Join-Path $PWD ("artifacts/gallery-"+[guid]::NewGuid().ToString('N').Substring(0,10))
        Write-Host "Gallery and UI checks in $env:LUMEN_TEST_HOME"
        New-Item -ItemType Directory -Force $env:LUMEN_TEST_HOME | Out-Null
        try {
            if ($env:LUMEN_ISOLATED_UI -eq '1'){& ./scripts/isolated.ps1 $exe '--gallery'}
            else {
                $p=Start-Process $exe -ArgumentList '--gallery' -WindowStyle Hidden -PassThru
                $p.WaitForExit()
                if($p.ExitCode){throw "Gallery failed"}
            }
            if(Test-Path (Join-Path $env:LUMEN_TEST_HOME 'error.txt')){throw (Get-Content (Join-Path $env:LUMEN_TEST_HOME 'error.txt') -Raw)}
            Get-ChildItem $env:LUMEN_TEST_HOME -Filter '*-checks.txt' | ForEach-Object { Write-Host "$($_.BaseName)  $(@(Get-Content $_.FullName).Count) passed" }
        } catch {
            # The isolated process can exit before the success path reads its diagnostics.
            $report=Join-Path $env:LUMEN_TEST_HOME 'error.txt'
            if(Test-Path -LiteralPath $report){Write-Host (Get-Content -LiteralPath $report -Encoding UTF8 -Raw)}
            throw
        } finally { $env:LUMEN_TEST_HOME=$oldHome }
    }
    'demo' {& ./scripts/demo.ps1 $exe}
    'matrix' {& ./scripts/matrix.ps1 $exe @Options}
    'probe' {& ./scripts/probe.ps1 $exe @Options}
    'bench' {Invoke-Sdk run --no-build -c Release --project tests -- bench @Options}
    'examples' {& ./scripts/examples.ps1 @Options}
    'portable' {& ./scripts/portable.ps1 @Options}
    'package' {& ./scripts/package.ps1 @Options}
    'reproduce' {& ./scripts/reproduce.ps1 @Options}
    'verify' {& ./scripts/verify.ps1 @Options}
}
