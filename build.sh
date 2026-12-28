#!/usr/bin/env bash
# Linux'ta (mono-complete ile) testleri çalıştırır ve dist/HafifMuzik.exe üretir.
set -euo pipefail
cd "$(dirname "$0")"
mkdir -p dist
mcs -langversion:5 -out:dist/Tests.exe tests/Tests.cs src/Core.cs
mono dist/Tests.exe
mcs -langversion:5 -sdk:4.5 -target:winexe -platform:x64 -optimize+ -win32icon:ikon.ico -out:dist/HafifMuzik.exe \
  -r:System.Drawing.dll -r:System.Windows.Forms.dll -r:System.Web.Extensions.dll \
  -r:System.IO.Compression.dll -r:System.IO.Compression.FileSystem.dll src/*.cs
ls -la dist/HafifMuzik.exe
