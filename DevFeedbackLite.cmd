@echo off
chcp 65001 >nul
setlocal
cd /d "%~dp0"
title DevFeedback (lite)
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0Tools\scripts\dev-feedback.ps1" -Mode lite %*
if errorlevel 1 pause
