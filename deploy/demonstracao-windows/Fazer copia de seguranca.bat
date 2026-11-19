@echo off
rem Faz agora uma cópia de segurança do banco e das chaves da demonstração. O "Iniciar CDML" já faz uma por dia sozinho;
rem esta é para quando quiser uma a mais (antes de um teste grande, por exemplo). Use com o banco ligado.
chcp 65001 >nul
setlocal
set "PGDATA=%LOCALAPPDATA%\CDML-demonstracao\banco"
"%~dp0postgres\bin\pg_ctl.exe" status -D "%PGDATA%" >nul 2>&1
if errorlevel 1 goto desligado
call "%~dp0copia-de-seguranca.cmd" fazer
goto fim
:desligado
echo O banco está desligado. Abra o "Iniciar CDML.bat" e rode este de novo.
:fim
pause
endlocal
