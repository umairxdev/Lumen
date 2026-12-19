param($exe,[int]$samples=0)
$ErrorActionPreference="Stop"
$target=Join-Path $PWD "artifacts/measure-$([guid]::NewGuid().ToString('N'))"
Copy-Item -LiteralPath (Split-Path $exe) -Destination $target -Recurse
foreach ($size in 100000,1000000) {
    $name="fixture-$size"
    foreach($n in 1,2,3) {
        if(!(Test-Path "artifacts/$name/run$n.csv")){throw "Build the benchmark fixture first with ./build.ps1 bench -Options $size"}
        $result = "artifacts/$name/ui$n"
        & ./scripts/probe.ps1 "$target/Lumen.exe" 200 0 $name "run$n.csv" 1000 | Tee-Object "$result.txt"
        Copy-Item "artifacts/$name/probe.csv" "$result.csv"
        Copy-Item "artifacts/$name/stages.csv" "$result-stages.csv"
    }
}
if ($samples) { & ./scripts/probe.ps1 "$target/Lumen.exe" 500 $samples idle | Tee-Object artifacts/idle.txt }
