$ErrorActionPreference='Stop'
[Console]::OutputEncoding=[System.Text.UTF8Encoding]::new($false)
$inputText=$env:LUMEN_ARG_value
$result=@{Text="Choose a version"; Items=@(
    @{Title="Lowercase";Value=$inputText.ToLowerInvariant()}
    @{Title="Uppercase";Value=$inputText.ToUpperInvariant()}
    @{Title="Title case";Value=[Globalization.CultureInfo]::CurrentCulture.TextInfo.ToTitleCase($inputText.ToLower())}
)}
[void][Reflection.Assembly]::Load('System.Web.Extensions, Version=4.0.0.0, Culture=neutral, PublicKeyToken=31bf3856ad364e35')
[Console]::WriteLine([System.Web.Script.Serialization.JavaScriptSerializer]::new().Serialize($result))