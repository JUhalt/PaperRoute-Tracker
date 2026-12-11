# PaperRoute Tracker license notice

Copyright © Joshua Uhalt 2026.

PaperRoute Tracker is free software: you can redistribute it and/or modify it under the terms of the GNU General Public License, version 3 only, as published by the Free Software Foundation.

SPDX-License-Identifier: GPL-3.0-only

PaperRoute Tracker is distributed in the hope that it will be useful, but WITHOUT ANY WARRANTY; without even the implied warranty of MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See [LICENSE.txt](LICENSE.txt) for the complete GNU General Public License.

This project-specific notice selects version 3 only. The instructional example in the standard license's appendix does not change that selection. Third-party components retain their own license terms.

## Third-party components

PaperRoute Tracker includes these components, each under the MIT License, on Windows, Linux and macOS unless a system is named:

- Avalonia (the app's windows, controls and styles), with MicroCom.Runtime and Tmds.DBus.Protocol, which it uses
- SkiaSharp and HarfBuzzSharp (drawing and text), copyright Xamarin, Inc. and Microsoft Corporation, with the Skia and HarfBuzz libraries of each system
- CommunityToolkit.Mvvm, copyright .NET Foundation and Contributors
- ClosedXML, ClosedXML.Parser, DocumentFormat.OpenXml, DocumentFormat.OpenXml.Framework, ExcelNumberFormat, RBush, and System.IO.Packaging (Excel workbooks)
- System.Security.Cryptography.ProtectedData (keys on Windows)
- Velopack (installation and updates), with Setup and Update.exe on Windows, UpdateNix on Linux and UpdateMac on macOS
- Microsoft.Extensions.AI.Abstractions, copyright .NET Foundation and contributors (used by the Anthropic SDK)
- the .NET runtime (Microsoft.NETCore.App), copyright .NET Foundation and Contributors, which the installed app bundles for its system, and on Windows the 1.0.x app's Microsoft.WindowsDesktop.App
- on Linux, the AppImage type-2 runtime, with the musl C library

and these, under the Apache License 2.0:

- Anthropic .NET SDK, copyright 2023 Anthropic, PBC (the optional AI assistant's Claude requests), whose third-party contributions from before its version 13.0.0 remain under the MIT License
- SixLabors.Fonts (Excel workbooks)

and these, under licences of their own:

- the Inter typeface, copyright 2020 The Inter Project Authors, under the SIL Open Font License 1.1
- on Windows, ANGLE (Avalonia.Angle.Windows.Natives), under the BSD 3-Clause License
- on Linux, inside the AppImage type-2 runtime: libfuse under the GNU Lesser General Public License 2.1, squashfuse under the BSD 2-Clause License, libzstd under the BSD 3-Clause License, and zlib under the zlib License

Their license texts, the package versions they cover and the systems that ship each, the third-party notices of SkiaSharp and HarfBuzzSharp, of the .NET Community Toolkit and of the .NET runtime, and where the source of libfuse is, are in [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt), installed beside this notice.
