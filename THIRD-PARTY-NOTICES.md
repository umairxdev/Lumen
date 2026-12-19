# Lumen third-party notices

Lumen's original source and mark use the [MIT license](LICENSE). The following software retains its own terms. License texts and attribution notices accompany both Windows packages in `third-party`. Versions apply to this preview.

| Component | Included material | License and attribution |
|---|---|---|
| [.NET](https://github.com/dotnet/runtime) and [Windows Desktop](https://github.com/dotnet/wpf) 10.0.16 | Runtime, WPF and Windows Forms | © .NET Foundation and contributors. [MIT](third-party/DotNet-MIT.txt), [Desktop](third-party/WindowsDesktop-MIT.txt), [runtime notices](third-party/DotNet-NOTICES.txt), [WPF](third-party/WPF-NOTICES.txt), [Windows Forms](third-party/WindowsForms-NOTICES.txt) |
| [Microsoft.Data.Sqlite](https://github.com/dotnet/efcore) and Microsoft.Data.Sqlite.Core 10.0.16 | SQLite driver | © .NET Foundation and contributors. [MIT](third-party/EFCore-MIT.txt) |
| [SQLitePCLRaw](https://github.com/ericsink/SQLitePCL.raw) 2.1.14 | core, bundle_e_sqlite3, lib.e_sqlite3, provider.e_sqlite3 | © 2014–2024 SourceGear, LLC. [Apache 2.0](third-party/Apache-2.0.txt) and [notices](third-party/SQLitePCLRaw-NOTICE.txt) |
| [SQLite](https://sqlite.org/copyright.html) | Native e_sqlite3 supplied by SQLitePCLRaw | Public domain dedication. The package notices above include details. |
| [ZXing.Net](https://www.nuget.org/packages/ZXing.Net/0.16.11) 0.16.11 | QR decoding | ZXing and ZXing.Net contributors. [Apache 2.0](third-party/ZXing-COPYING.txt) |
| [C#/WinRT](https://github.com/microsoft/CsWinRT) 2.3.1 | WinRT.Runtime and generated bindings for the media helper | © Microsoft Corporation. [MIT](third-party/CsWinRT-MIT.txt) and [notices](third-party/CsWinRT-NOTICES.txt) |

The build reads [Windows SDK](https://www.nuget.org/packages/Microsoft.Windows.SDK.NET.Ref/10.0.19041.57) metadata for API definitions. It uses C#/WinRT to generate the selected projection. The Windows SDK package, metadata, prebuilt Microsoft.Windows.SDK.NET.dll, SDK tools, compilers and [WiX 5.0.2](https://www.nuget.org/packages/wix/5.0.2) are not shipped. Graphics, Segoe fonts and Windows system icons are accessed through the user's operating system. No third-party product artwork is bundled.

The example extensions, browser integration and translation wrapper are Lumen code. Speech, translation and AI engines, Python packages, weights, voices and datasets are optional and absent from these releases. Check the terms of each before using or redistributing it. An engine's license can differ from a model's license. The scripts do not include access to any paid services.
