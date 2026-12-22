# bsdiff

RetooledPatch/Build/BsDiff.cs and RetooledPatch/BsPatch.cs are C# ports of bsdiff/bspatch 4.3
(https://www.daemonology.net/bsdiff/), modified to write uncompressed streams. bsdiff is licensed under the
BSD 2-Clause License.

Copyright 2003-2005 Colin Percival
All rights reserved

Redistribution and use in source and binary forms, with or without
modification, are permitted providing that the following conditions
are met:

1. Redistributions of source code must retain the above copyright
   notice, this list of conditions and the following disclaimer.
2. Redistributions in binary form must reproduce the above copyright
   notice, this list of conditions and the following disclaimer in the
   documentation and/or other materials provided with the distribution.

THIS SOFTWARE IS PROVIDED BY THE AUTHOR ``AS IS'' AND ANY EXPRESS OR
IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED
WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE
ARE DISCLAIMED. IN NO EVENT SHALL THE AUTHOR BE LIABLE FOR ANY
DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL
DAMAGES (INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS
OR SERVICES; LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION)
HOWEVER CAUSED AND ON ANY THEORY OF LIABILITY, WHETHER IN CONTRACT,
STRICT LIABILITY, OR TORT (INCLUDING NEGLIGENCE OR OTHERWISE) ARISING
IN ANY WAY OUT OF THE USE OF THIS SOFTWARE, EVEN IF ADVISED OF THE
POSSIBILITY OF SUCH DAMAGE.

# ZstdSharp

RetooledPatch uses ZstdSharp (NuGet package `ZstdSharp.Port`, https://github.com/oleg-st/ZstdSharp),
a C#  port of zstd. Both are licensed under the MIT License (zstd: BSD/GPLv2 dual license; used under BSD).

# TxFileManager

RetooledPatch uses TxFileManager (NuGet package `TxFileManager`, https://github.com/chinhdo/txFileManager),
which is licensed under the MIT License.

# K4os.Compression.LZ4

RetooledPatch uses K4os.Compression.LZ4 (NuGet package `K4os.Compression.LZ4`, https://github.com/oleg-st/ZstdSharp),
which is licensed under the MIT License.

# Lzma.Net

RetooledPatch uses Lzma.Net (NuGet package `Lzma.Net`, https://github.com/zcsizmadia/Lzma.Net),
which is licensed under the 0BSD License.

# AssetsTools.NET

RetooledPatch.Tests uses AssetsTools.NET (NuGet package `AssetsTools.NET`, https://github.com/nesrak1/AssetsTools.NET),
which is  licensed under the MIT License.

# DotMake.CommandLine

RetooledPatch.Cli uses DotMake.CommandLine (NuGet package `DotMake.CommandLine`, https://github.com/dotmake-build/command-line),
which is licensed under the MIT License.

# System.CommandLine

RetooledPatch.Cli uses System.CommandLine, through DotMake.CommandLine
(NuGet package `System.CommandLine`, https://github.com/dotnet/command-line-api),
which is licensed under the MIT License.

# FastEnum

RetooledLauncher.Common uses FastEnum (NuGet package `FastEnum`, https://github.com/xin9le/FastEnum),
which is licensed under the MIT License.

# Octokit

RetooledLauncher.Core uses Octokit (NuGet package `Octokit`, https://github.com/octokit/octokit.net),
which is licensed under the MIT License.

# Refit

RetooledLauncher.Core uses Refit, through Refit.HttpClientFactory (NuGet package `Refit`, https://github.com/reactiveui/refit),
which is licensed under the MIT License.

# Avalonia

RetooledLauncher uses Avalonia (NuGet package `Avalonia`, https://github.com/AvaloniaUI/Avalonia/),
which is licensed under the MIT License.

# CommunityToolkit.Mvvm

RetooledLauncher uses CommunityToolkit.Mvvm (NuGet package `CommunityToolkit.Mvvm`, https://github.com/CommunityToolkit/dotnet),
which is licensed under the MIT License.

# HanumanInstitude.MvvmDialogs

RetooledLauncher uses HanumanInstitude.MvvmDialogs, through HanumanInstitude.MvvmDialogs.Avalonia
(NuGet Package `HanumanInstitude.MvvmDialogs`, https://github.com/mysteryx93/HanumanInstitute.MvvmDialogs),
which is licensed under the MIT license.

# MessageBox.Avalonia

RetooledLauncher uses MessageBox.Avalonia, through HanumanInstitude.MvvmDialogs.Avalonia.MessageBox
(NuGet Package `MessageBox.Avalonia`, https://github.com/CreateLab/MessageBox.Avalonia),
which is licensed under the MIT license.

# ObservableCollections

RetooledLauncher and RetooledLauncher.Core uses ObservableCollections,
(NuGet Package `ObservableCollections`, https://github.com/Cysharp/ObservableCollections),
which is licensed under the MIT license.

# MarkView.Avalonia

RetooledLauncher uses MarkView.Avalonia (NuGet package `MarkView.Avalonia`, https://github.com/Kryptos-FR/MarkView.Avalonia),
which is licensed under the MIT License.

# Velopack

RetooledLauncher uses Velopack (NuGet package `Velopack`, https://github.com/velopack/velopack),
which is licensed under the MIT License.

# Serilog

RetooledLauncher and RetooledPatch.CLI use Serilog (NuGet package `Serilog`, https://www.nuget.org/packages/Serilog),
which is licensed under the Apache-2.0 license.
A copy of the license is provided at the end of this file.

# Svg.Skia

RetooledLauncher uses Svg.Skia, through Svg.Controls.Skia.Avalonia
(NuGet package `Svg.Controls.Skia.Avalonia`, https://github.com/wieslawsoltes/Svg.Skia),
which is licensed under the MIT License.

#   xunit.v3

RetooledLauncher.Tests and RetooledPatch.Tests use  xunit.v3 (NuGet package ` xunit.v3`, https://github.com/xunit/xunit),
which is licensed under the Apache-2.0 license.
A copy of the license is provided at the end of this file.

# JetBrains Mono

RetooledLauncher packages the JetBrains Mono font,
which is licensed under the SIL Open Font License 1.1

Copyright 2020 The JetBrains Mono Project Authors
https://openfontlicense.org/


Apache License
Version 2.0, January 2004
http://www.apache.org/licenses/

TERMS AND CONDITIONS FOR USE, REPRODUCTION, AND DISTRIBUTION

1. Definitions.

"License" shall mean the terms and conditions for use, reproduction, and
distribution as defined by Sections 1 through 9 of this document.

"Licensor" shall mean the copyright owner or entity authorized by the copyright
owner that is granting the License.

"Legal Entity" shall mean the union of the acting entity and all other entities
that control, are controlled by, or are under common control with that entity.
For the purposes of this definition, "control" means (i) the power, direct or
indirect, to cause the direction or management of such entity, whether by
contract or otherwise, or (ii) ownership of fifty percent (50%) or more of the
outstanding shares, or (iii) beneficial ownership of such entity.

"You" (or "Your") shall mean an individual or Legal Entity exercising
permissions granted by this License.

"Source" form shall mean the preferred form for making modifications, including
but not limited to software source code, documentation source, and configuration
files.

"Object" form shall mean any form resulting from mechanical transformation or
translation of a Source form, including but not limited to compiled object code,
generated documentation, and conversions to other media types.

"Work" shall mean the work of authorship, whether in Source or Object form, made
available under the License, as indicated by a copyright notice that is included
in or attached to the work (an example is provided in the Appendix below).

"Derivative Works" shall mean any work, whether in Source or Object form, that
is based on (or derived from) the Work and for which the editorial revisions,
annotations, elaborations, or other modifications represent, as a whole, an
original work of authorship. For the purposes of this License, Derivative Works
shall not include works that remain separable from, or merely link (or bind by
name) to the interfaces of, the Work and Derivative Works thereof.

"Contribution" shall mean any work of authorship, including the original version
of the Work and any modifications or additions to that Work or Derivative Works
thereof, that is intentionally submitted to Licensor for inclusion in the Work
by the copyright owner or by an individual or Legal Entity authorized to submit
on behalf of the copyright owner. For the purposes of this definition,
"submitted" means any form of electronic, verbal, or written communication sent
to the Licensor or its representatives, including but not limited to
communication on electronic mailing lists, source code control systems, and
issue tracking systems that are managed by, or on behalf of, the Licensor for
the purpose of discussing and improving the Work, but excluding communication
that is conspicuously marked or otherwise designated in writing by the copyright
owner as "Not a Contribution."

"Contributor" shall mean Licensor and any individual or Legal Entity on behalf
of whom a Contribution has been received by Licensor and subsequently
incorporated within the Work.

2. Grant of Copyright License.

Subject to the terms and conditions of this License, each Contributor hereby
grants to You a perpetual, worldwide, non-exclusive, no-charge, royalty-free,
irrevocable copyright license to reproduce, prepare Derivative Works of,
publicly display, publicly perform, sublicense, and distribute the Work and such
Derivative Works in Source or Object form.

3. Grant of Patent License.

Subject to the terms and conditions of this License, each Contributor hereby
grants to You a perpetual, worldwide, non-exclusive, no-charge, royalty-free,
irrevocable (except as stated in this section) patent license to make, have
made, use, offer to sell, sell, import, and otherwise transfer the Work, where
such license applies only to those patent claims licensable by such Contributor
that are necessarily infringed by their Contribution(s) alone or by combination
of their Contribution(s) with the Work to which such Contribution(s) was
submitted. If You institute patent litigation against any entity (including a
cross-claim or counterclaim in a lawsuit) alleging that the Work or a
Contribution incorporated within the Work constitutes direct or contributory
patent infringement, then any patent licenses granted to You under this License
for that Work shall terminate as of the date such litigation is filed.

4. Redistribution.

You may reproduce and distribute copies of the Work or Derivative Works thereof
in any medium, with or without modifications, and in Source or Object form,
provided that You meet the following conditions:

You must give any other recipients of the Work or Derivative Works a copy of
this License; and
You must cause any modified files to carry prominent notices stating that You
changed the files; and
You must retain, in the Source form of any Derivative Works that You distribute,
all copyright, patent, trademark, and attribution notices from the Source form
of the Work, excluding those notices that do not pertain to any part of the
Derivative Works; and
If the Work includes a "NOTICE" text file as part of its distribution, then any
Derivative Works that You distribute must include a readable copy of the
attribution notices contained within such NOTICE file, excluding those notices
that do not pertain to any part of the Derivative Works, in at least one of the
following places: within a NOTICE text file distributed as part of the
Derivative Works; within the Source form or documentation, if provided along
with the Derivative Works; or, within a display generated by the Derivative
Works, if and wherever such third-party notices normally appear. The contents of
the NOTICE file are for informational purposes only and do not modify the
License. You may add Your own attribution notices within Derivative Works that
You distribute, alongside or as an addendum to the NOTICE text from the Work,
provided that such additional attribution notices cannot be construed as
modifying the License.
You may add Your own copyright statement to Your modifications and may provide
additional or different license terms and conditions for use, reproduction, or
distribution of Your modifications, or for any such Derivative Works as a whole,
provided Your use, reproduction, and distribution of the Work otherwise complies
with the conditions stated in this License.

5. Submission of Contributions.

Unless You explicitly state otherwise, any Contribution intentionally submitted
for inclusion in the Work by You to the Licensor shall be under the terms and
conditions of this License, without any additional terms or conditions.
Notwithstanding the above, nothing herein shall supersede or modify the terms of
any separate license agreement you may have executed with Licensor regarding
such Contributions.

6. Trademarks.

This License does not grant permission to use the trade names, trademarks,
service marks, or product names of the Licensor, except as required for
reasonable and customary use in describing the origin of the Work and
reproducing the content of the NOTICE file.

7. Disclaimer of Warranty.

Unless required by applicable law or agreed to in writing, Licensor provides the
Work (and each Contributor provides its Contributions) on an "AS IS" BASIS,
WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied,
including, without limitation, any warranties or conditions of TITLE,
NON-INFRINGEMENT, MERCHANTABILITY, or FITNESS FOR A PARTICULAR PURPOSE. You are
solely responsible for determining the appropriateness of using or
redistributing the Work and assume any risks associated with Your exercise of
permissions under this License.

8. Limitation of Liability.

In no event and under no legal theory, whether in tort (including negligence),
contract, or otherwise, unless required by applicable law (such as deliberate
and grossly negligent acts) or agreed to in writing, shall any Contributor be
liable to You for damages, including any direct, indirect, special, incidental,
or consequential damages of any character arising as a result of this License or
out of the use or inability to use the Work (including but not limited to
damages for loss of goodwill, work stoppage, computer failure or malfunction, or
any and all other commercial damages or losses), even if such Contributor has
been advised of the possibility of such damages.

9. Accepting Warranty or Additional Liability.

While redistributing the Work or Derivative Works thereof, You may choose to
offer, and charge a fee for, acceptance of support, warranty, indemnity, or
other liability obligations and/or rights consistent with this License. However,
in accepting such obligations, You may act only on Your own behalf and on Your
sole responsibility, not on behalf of any other Contributor, and only if You
agree to indemnify, defend, and hold each Contributor harmless for any liability
incurred by, or claims asserted against, such Contributor by reason of your
accepting any such warranty or additional liability.

END OF TERMS AND CONDITIONS
