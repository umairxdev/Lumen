param($exe)
$env:LUMEN_TEST_HOME=Join-Path $PWD "artifacts/demo-$([guid]::NewGuid().ToString('N'))"
New-Item -ItemType Directory $env:LUMEN_TEST_HOME | Out-Null
try {
    $demo=Start-Process $exe -ArgumentList '--demo' -PassThru -WindowStyle Hidden
    if (!$demo.WaitForExit(60000)){throw "Demo timed out. See $env:LUMEN_TEST_HOME"}
    Get-Content "$env:LUMEN_TEST_HOME/demo.txt"
    if ($demo.ExitCode -or (Select-String -Path "$env:LUMEN_TEST_HOME/demo.txt" -Pattern "^FAIL")){throw 'Demo failed'}
    Copy-Item "$env:LUMEN_TEST_HOME/palette.png" "artifacts/palette.png"
} finally {Remove-Item Env:LUMEN_TEST_HOME}
