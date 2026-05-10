@echo off
if not exist "%~dp0UgreenMouseFix.exe" call "%~dp0Build UGREEN Mouse Fix.bat"
start "" "%~dp0UgreenMouseFix.exe"
