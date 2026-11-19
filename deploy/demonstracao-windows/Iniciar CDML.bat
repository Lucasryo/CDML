@echo off
rem CDML - demonstração no Windows. Dois cliques: prepara o banco na primeira vez, sobe o sistema e abre o navegador.
rem Dados FICTÍCIOS (a prévia). Os dados ficam em %LOCALAPPDATA%\CDML-demonstracao; nada sai deste computador.
chcp 65001 >nul
setlocal
title CDML - demonstração (feche esta janela para desligar o sistema)

set "RAIZ=%~dp0"
set "PG=%RAIZ%postgres\bin"
set "DADOS=%LOCALAPPDATA%\CDML-demonstracao"
set "PGDATA=%DADOS%\banco"
set "PORTA_BANCO=54329"
set "ENDERECO=http://localhost:5117"

if not exist "%DADOS%" mkdir "%DADOS%"

if exist "%PGDATA%\PG_VERSION" goto banco_pronto
echo Preparando o banco de dados. Só na primeira vez, leva uns segundos...
"%PG%\initdb.exe" -D "%PGDATA%" -U cdml -A trust -E UTF8 --no-locale > "%DADOS%\preparo-do-banco.log" 2>&1
if errorlevel 1 goto erro_preparo
:banco_pronto

"%PG%\pg_ctl.exe" status -D "%PGDATA%" >nul 2>&1
if not errorlevel 1 goto banco_ligado
echo Ligando o banco de dados...
"%PG%\pg_ctl.exe" start -D "%PGDATA%" -l "%DADOS%\banco.log" -o "-p %PORTA_BANCO% -h 127.0.0.1" -w >nul
if errorlevel 1 goto erro_banco
:banco_ligado

"%PG%\psql.exe" -h 127.0.0.1 -p %PORTA_BANCO% -U cdml -d postgres -tAc "select 1 from pg_database where datname = 'cdml'" | findstr "1" >nul
if not errorlevel 1 goto base_existe
"%PG%\createdb.exe" -h 127.0.0.1 -p %PORTA_BANCO% -U cdml cdml
if errorlevel 1 goto erro_banco
:base_existe

echo Conferindo as tabelas...
"%PG%\psql.exe" -h 127.0.0.1 -p %PORTA_BANCO% -U cdml -d cdml -v ON_ERROR_STOP=1 -q -f "%RAIZ%banco.sql" > "%DADOS%\atualizacao-do-banco.log" 2>&1
if errorlevel 1 goto erro_tabelas

set "ConnectionStrings__Clinica=Host=127.0.0.1;Port=%PORTA_BANCO%;Database=cdml;Username=cdml"
set "ASPNETCORE_ENVIRONMENT=Demonstracao"
set "ASPNETCORE_URLS=%ENDERECO%"
set "Telas__Previa=true"
set "Acesso__PastaDasChaves=%DADOS%\chaves"

rem O sistema acha as telas (wwwroot) a partir da pasta em que roda: a dele.
cd /d "%RAIZ%app"

if exist "%DADOS%\primeiro-acesso.txt" goto acesso_criado
"%RAIZ%app\CDML.Web.exe" acesso criar-gestor --nome "Gestora Ficticia" --email gestora@demonstracao.local > "%DADOS%\primeiro-acesso.txt" 2>&1
if errorlevel 1 goto erro_acesso
:acesso_criado

echo.
echo ================================================================
echo  CDML - demonstração com dados fictícios
echo  Endereço: %ENDERECO%
echo  E-mail:   gestora@demonstracao.local
echo.
type "%DADOS%\primeiro-acesso.txt"
echo.
echo  Na primeira entrada: troque a senha e cadastre o aplicativo
echo  autenticador do celular (Google ou Microsoft Authenticator).
echo  Senha vencida ou celular perdido: "Nova senha provisoria.bat".
echo  Para desligar: feche esta janela e rode "Parar CDML.bat".
echo ================================================================
echo.

start "" cmd /c "timeout /t 6 /nobreak >nul & start "" %ENDERECO%"
"%RAIZ%app\CDML.Web.exe"
goto fim

:erro_preparo
echo Não consegui preparar o banco. O detalhe está em "%DADOS%\preparo-do-banco.log".
goto pausa
:erro_banco
echo Não consegui ligar o banco. O detalhe está em "%DADOS%\banco.log".
echo Se outra cópia estiver aberta, feche-a e rode "Parar CDML.bat" antes.
goto pausa
:erro_tabelas
echo Não consegui preparar as tabelas. O detalhe está em "%DADOS%\atualizacao-do-banco.log".
goto pausa
:erro_acesso
echo Não consegui criar o acesso da gestora. O detalhe está em "%DADOS%\primeiro-acesso.txt".
del "%DADOS%\primeiro-acesso.txt" >nul 2>&1
goto pausa
:pausa
pause
:fim
endlocal
