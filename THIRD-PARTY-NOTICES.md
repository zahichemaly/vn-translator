# Third-party notices

vnt is written from scratch, apart from one piece of code ported from GARbro, and it includes data from the same
project. Both programs carry the .NET runtime, so nothing needs installing, and the desktop app in `bin\` also
carries the Windows App SDK and the WebView2 loader. Their notices follow.

## GARbro

- **Code:** vnt's cxdec decryption for KiriKiri archives (`src/Vnt.KiriKiri/Xp3/Cxdec.cs`) is ported from GARbro's
  `ArcFormats/KiriKiri/KiriKiriCx.cs`: the code generator, the programs it generates and how their results XOR a
  file. How vnt works out a game's settings (`CxdecKeySearch.cs`) is its own.
- **Data:** two lists built into `vnt.exe` are imported from GARbro's game database, `Formats.dat`:
  - **Shiina Rio games** (`src/Vnt.ShiinaRio/Warc/KnownSchemes.json`): for each game, the extra encryption steps of
    engine 2.49 and later and the decode tables. vnt's code for those steps is its own, written from GARbro's
    description.
  - **KiriKiri cxdec games whose plugin hides its control block** (`src/Vnt.KiriKiri/Xp3/KnownCxdecBlocks.json`):
    for 63 games, the control block GARbro stores and the game's settings.

- **Project:** <https://github.com/morkt/GARbro>
- **License:** MIT

```
The MIT License (MIT)

Copyright (c) 2014-2020 morkt

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

## .NET

- **What:** the .NET runtime and libraries, which `vnt.exe` and `bin\vnt-app.exe` carry, trimmed to what they use,
  and in the app, the Windows API projection for .NET (`WinRT.Runtime.dll` and `Microsoft.Windows.SDK.NET.dll`, from
  C#/WinRT, <https://github.com/microsoft/CsWinRT>, also MIT).
- **Project:** <https://github.com/dotnet/runtime>, whose third-party notices are in its `THIRD-PARTY-NOTICES.TXT`
- **License:** MIT

```
The MIT License (MIT)

Copyright (c) .NET Foundation and Contributors

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

## Windows App SDK

- **What:** WinUI 3 and the parts of the Windows App SDK it needs, in `bin\`: the files whose names start with
  `Microsoft.UI`, `Microsoft.Windows` (apart from `Microsoft.Windows.SDK.NET.dll`), `Microsoft.WindowsAppRuntime` or
  `Microsoft.WinUI`, the `Microsoft.UI.Xaml\` and `en-us\` folders, and the other DLLs that come with them, such as
  `MRM.dll` and `CoreMessagingXP.dll`.
- **Project:** <https://github.com/microsoft/WindowsAppSDK>
- **License:** the Microsoft Software License Terms for the Windows App SDK, which apply to those files and which you
  accept by using them. Their full text is `bin\WindowsAppSDK-license.txt`, and the notices of the open-source
  code inside the Windows App SDK are `bin\WindowsAppSDK-NOTICE.txt`.

## WebView2

- **What:** `Microsoft.Web.WebView2.Core.dll` and `WebView2Loader.dll` in `bin\`, which WinUI brings along.
- **Project:** <https://www.nuget.org/packages/Microsoft.Web.WebView2>
- **License:** BSD-style

```
Copyright (C) Microsoft Corporation. All rights reserved.

Redistribution and use in source and binary forms, with or without
modification, are permitted provided that the following conditions are
met:

   * Redistributions of source code must retain the above copyright
notice, this list of conditions and the following disclaimer.
   * Redistributions in binary form must reproduce the above
copyright notice, this list of conditions and the following disclaimer
in the documentation and/or other materials provided with the
distribution.
   * The name of Microsoft Corporation, or the names of its contributors 
may not be used to endorse or promote products derived from this
software without specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS
"AS IS" AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT
LIMITED TO, THE IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR
A PARTICULAR PURPOSE ARE DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT
OWNER OR CONTRIBUTORS BE LIABLE FOR ANY DIRECT, INDIRECT, INCIDENTAL,
SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES (INCLUDING, BUT NOT
LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES; LOSS OF USE,
DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON ANY
THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE
OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
```