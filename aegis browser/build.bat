@echo off
setlocal
set CSC=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe

if not exist "%CSC%" (
    echo ERROR: .NET Framework 4.x csc.exe not found at %CSC%
    exit /b 1
)

echo Compiling Aegis Browser v2 (x64, native WinForms + WebView2 + DPAPI)...
set ICON_ARG=
if exist "assets\aegis_tiger.ico" set ICON_ARG=/win32icon:assets\aegis_tiger.ico
"%CSC%" /nologo /target:winexe /platform:x64 /optimize+ %ICON_ARG% /out:AegisBrowser_v2.5.exe ^
  /reference:System.dll ^
  /reference:System.Drawing.dll ^
  /reference:System.Windows.Forms.dll ^
  /reference:System.Web.Extensions.dll ^
  /reference:System.Security.dll ^
  /reference:Microsoft.Web.WebView2.Core.dll ^
  /reference:Microsoft.Web.WebView2.WinForms.dll ^
  src\Program.cs ^
  src\BrowserModels.cs ^
  src\FilterUpdater.cs ^
  src\ShieldEngine.cs ^
  src\NewTabServer.cs ^
  src\ManagerDialogs.cs ^
  src\ShieldsPopup.cs ^
  src\CustomizeDialog.cs ^
  src\SettingsDialog.cs ^
  src\MainForm.cs

if %ERRORLEVEL% NEQ 0 (
    echo Build FAILED.
    exit /b %ERRORLEVEL%
)

echo Build OK: AegisBrowser_v2.5.exe
endlocal
