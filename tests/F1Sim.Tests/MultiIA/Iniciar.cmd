@echo off
setlocal
title F1Sim - Protocolo multi-IA
"%~dp0multi-ia.exe" abrir
set "resultado=%errorlevel%"
pause
exit /b %resultado%
