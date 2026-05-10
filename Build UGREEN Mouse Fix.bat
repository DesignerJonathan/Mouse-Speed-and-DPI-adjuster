@echo off
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0MakeIcon.ps1"
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /win32icon:"%~dp0UgreenMouseFix.ico" /out:"%~dp0UgreenMouseFix.exe" /reference:System.Windows.Forms.dll /reference:System.Drawing.dll "%~dp0UgreenMouseFix.cs"
if errorlevel 1 pause
