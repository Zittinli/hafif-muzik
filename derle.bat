@echo off
rem Windows'un icindeki C# derleyicisiyle HafifMuzik.exe uretir. Ek kurulum gerekmez.
setlocal
cd /d "%~dp0"
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" (
  echo C# derleyicisi bulunamadi: %CSC%
  pause
  exit /b 1
)
"%CSC%" /nologo /codepage:65001 /target:winexe /platform:x64 /optimize+ /win32icon:ikon.ico /out:HafifMuzik.exe ^
  /r:System.Web.Extensions.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll src\*.cs
if errorlevel 1 (
  echo Derleme basarisiz oldu.
  pause
  exit /b 1
)
echo Hazir: %CD%\HafifMuzik.exe
start "" "HafifMuzik.exe"
