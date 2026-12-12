@echo off
cd /d "%~dp0"
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
if not exist "%CSC%" (
  echo Could not find the .NET Framework C# compiler.
  pause
  exit /b 1
)
"%CSC%" /nologo /target:winexe /out:PPEBTransfer.exe /win32icon:app.ico /resource:app.ico,app.ico /resource:logo.png,logo.png /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.IO.Compression.dll MainForm.cs Protocol.cs
if errorlevel 1 (
  echo.
  echo BUILD FAILED
) else (
  echo.
  echo Success: PPEBTransfer.exe
)
pause
