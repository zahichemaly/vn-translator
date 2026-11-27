# Third-party notices

vnt is written from scratch, apart from one piece of code ported from the project below, and it includes data from
the same project.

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
