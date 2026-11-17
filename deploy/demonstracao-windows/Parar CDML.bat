@echo off
rem Desliga o banco da demonstração (o sistema desliga ao fechar a janela do "Iniciar CDML").
chcp 65001 >nul
set "PGDATA=%LOCALAPPDATA%\CDML-demonstracao\banco"
"%~dp0postgres\bin\pg_ctl.exe" stop -D "%PGDATA%" -m fast
echo Banco desligado.
pause
