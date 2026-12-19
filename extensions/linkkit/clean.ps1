$ErrorActionPreference='Stop'
[Console]::OutputEncoding=[System.Text.UTF8Encoding]::new($false)
$raw=$env:LUMEN_ARG_url.Trim()
$uri=$null
if($raw -match '[\s<>\\]' -or ![Uri]::TryCreate($raw,[UriKind]::Absolute,[ref]$uri) -or
   $uri.Scheme -notin 'http','https' -or $uri.UserInfo -or !$uri.Host){
    throw 'Use a complete HTTP or HTTPS address without credentials or spaces.'
}
$parts=$raw -split '#',2
$address=$parts[0] -split '\?',2
$clean=$address[0]
if($address.Length -gt 1){
    $keep=@($address[1] -split '&' | Where-Object {
        $key=[Uri]::UnescapeDataString(($_ -split '=',2)[0])
        $key -notmatch '^(utm_.*|fbclid|gclid|msclkid|dclid|mc_cid|mc_eid|igshid)$'
    })
    if($keep.Count){$clean+='?'+($keep -join '&')}
}
if($parts.Length -gt 1){$clean+='#'+$parts[1]}
if($env:LUMEN_COMMAND -eq 'strip'){
    [Console]::WriteLine($clean)
    return
}
$label=$env:LUMEN_ARG_title
if([string]::IsNullOrWhiteSpace($label)){$label=$uri.Host}
$label=$label.Replace('\','\\').Replace('[','\[').Replace(']','\]')
$result=@{Text="Choose a format";Items=@(
    @{Title="Clean link";Value=$clean}
    @{Title="Markdown";Value="[$label](<$clean>)"}
    @{Title="Domain";Value=$uri.Host}
    @{Title="Original link";Value=$raw}
)}
[void][Reflection.Assembly]::Load('System.Web.Extensions, Version=4.0.0.0, Culture=neutral, PublicKeyToken=31bf3856ad364e35')
[Console]::WriteLine([System.Web.Script.Serialization.JavaScriptSerializer]::new().Serialize($result))