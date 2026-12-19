param($exe,[int]$cycles=200,[int]$seconds=10,[string]$name='probe',[string]$fixture='',[int]$edits=1000)
$env:LUMEN_TEST_HOME=Join-Path $PWD "artifacts/$name"
New-Item -ItemType Directory $env:LUMEN_TEST_HOME -Force | Out-Null
try {
    $params="--probe $cycles $seconds"
    if ($fixture) { $params+=" $fixture $edits" }
    if($env:LUMEN_ISOLATED_UI -eq "1"){
        & "$PSScriptRoot/isolated.ps1" $exe $params
    } else {
        $probe=Start-Process $exe -ArgumentList $params -PassThru -WindowStyle Hidden
        $probe.WaitForExit()
        if($probe.ExitCode){throw 'Probe failed'}
    }
    $rows=Import-Csv "$env:LUMEN_TEST_HOME/probe.csv"
    $rows | Group-Object workload | ForEach-Object {
        $values=@($_.Group | Where-Object valid -eq '1' | ForEach-Object {[double]$_.ms} | Sort-Object)
        if(!$values.Count){throw "No usable frames for $($_.Name)"}
        "$($_.Name) n=$($_.Count) invalid=$($_.Count-$values.Count) median=$($values[[math]::Ceiling($values.Count*.50)-1]) p95=$($values[[math]::Ceiling($values.Count*.95)-1]) p99=$($values[[math]::Ceiling($values.Count*.99)-1]) worst=$($values[-1])"
        if($_.Name -in 'hidden','visible') { $_.Group | Measure-Object privateWS,privateBytes,cpu,handles,threads -Maximum -Average | Format-Table Property,Average,Maximum }
    }
} finally {Remove-Item Env:LUMEN_TEST_HOME}
