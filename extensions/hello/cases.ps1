$ErrorActionPreference='Stop'
[Console]::OutputEncoding=[System.Text.UTF8Encoding]::new($false)
$inputText=$env:LUMEN_ARG_value
@{ Text="Choose a version"; Items=@(
    @{Title="Lowercase";Value=$inputText.ToLowerInvariant()}
    @{Title="Uppercase";Value=$inputText.ToUpperInvariant()}
    @{Title="Title case";Value=(Get-Culture).TextInfo.ToTitleCase($inputText.ToLower())}
) } | ConvertTo-Json -Depth 3 -Compress
