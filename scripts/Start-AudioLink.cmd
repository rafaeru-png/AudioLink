@echo off
setlocal
set "appDir=%~dp0"
if not exist "%appDir%AudioLink.exe" set "appDir=%~dp0..\"
cd /d "%appDir%"
start "AudioLink" "%appDir%AudioLink.exe"
