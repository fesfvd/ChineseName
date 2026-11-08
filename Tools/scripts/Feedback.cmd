@echo off
chcp 65001 >nul
setlocal
cd /d "%~dp0"
title ChineseName Feedback Collector
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0collect-feedback.ps1" %*
if errorlevel 1 pause
