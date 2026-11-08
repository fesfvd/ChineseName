@echo off
chcp 65001 >nul
setlocal
cd /d "%~dp0"
title DevFeedback (auto)
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0Tools\scripts\dev-feedback.ps1" %*
if errorlevel 1 pause
