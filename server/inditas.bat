@echo off
rem Lumi agya, hangja es fule. A szemuveghez Wi-Fin vagy kabelen magatol kapcsolodik.
title Lumi
cd /d "%~dp0"
set PYTHONIOENCODING=utf-8
set PYTHONUNBUFFERED=1
chcp 65001 >nul
"C:\HUB\.venv\Scripts\python.exe" lumi_server.py
pause
