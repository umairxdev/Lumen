$ErrorActionPreference='Stop'
[Console]::OutputEncoding=[System.Text.UTF8Encoding]::new($false)
[Console]::WriteLine(('{0}, {1}!' -f $env:LUMEN_SETTING_greeting,$env:LUMEN_ARG_name))
