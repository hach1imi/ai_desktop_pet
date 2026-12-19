@echo off
setlocal
set "CSC=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
set "WPF=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\WPF"
set "DIR=%~dp0"

echo Compiling HakimiPet.exe ...
"%CSC%" /nologo /codepage:65001 /target:winexe /optimize+ ^
  /out:"%DIR%HakimiPet.exe" ^
  /win32icon:"%DIR%sprites\logo.ico" ^
  /r:"%WPF%\PresentationFramework.dll" ^
  /r:"%WPF%\PresentationCore.dll" ^
  /r:"%WPF%\WindowsBase.dll" ^
  /r:System.Xaml.dll ^
  /r:System.dll ^
  /r:System.Core.dll ^
  /r:System.Drawing.dll ^
  /r:System.Windows.Forms.dll ^
  /r:System.Web.Extensions.dll ^
  "%DIR%HakimiPet.cs" "%DIR%Companions.cs" "%DIR%CodexFeed.cs" "%DIR%QwenCompanion.cs" "%DIR%Motion.cs" "%DIR%Transitions.cs" "%DIR%PetConfig.cs"

if errorlevel 1 (
  echo [ERROR] Build failed!
  exit /b 1
)
echo [OK] Built %DIR%HakimiPet.exe
