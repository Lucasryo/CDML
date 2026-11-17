@echo off
rem Senha provisória nova para a gestora da demonstração (a primeira vale 72 h) e o aplicativo zerado,
rem para cadastrar de novo (celular trocado ou perdido). Use com o banco ligado ("Iniciar CDML" aberto).
chcp 65001 >nul
setlocal
set "DADOS=%LOCALAPPDATA%\CDML-demonstracao"
set "ConnectionStrings__Clinica=Host=127.0.0.1;Port=54329;Database=cdml;Username=cdml"
set "ASPNETCORE_ENVIRONMENT=Demonstracao"
set "Telas__Previa=true"
set "Acesso__PastaDasChaves=%DADOS%\chaves"
cd /d "%~dp0app"
"%~dp0app\CDML.Web.exe" acesso senha-provisoria --email gestora@demonstracao.local --zerar-aplicativo > "%DADOS%\primeiro-acesso.txt" 2>&1
type "%DADOS%\primeiro-acesso.txt"
pause
endlocal
