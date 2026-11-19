@echo off
rem Volta o banco e a pasta das chaves da demonstração para uma cópia de segurança.
rem A ordem protege o que existe: 1) restaura a cópia escolhida num banco à parte e confere; 2) faz uma cópia do estado
rem de agora; 3) só então troca. Se um passo falha, o banco atual fica como estava.
rem Serve também num computador novo: descompacte o pacote, aponte a pasta das cópias e rode este antes do "Iniciar CDML".
chcp 65001 >nul
setlocal EnableExtensions
title CDML - restaurar cópia de segurança

set "RAIZ=%~dp0"
set "PG=%RAIZ%postgres\bin"
set "DADOS=%LOCALAPPDATA%\CDML-demonstracao"
set "PGDATA=%DADOS%\banco"
set "PORTA_BANCO=54329"
set "DESTINO=%DADOS%\copias"
set "ESCOLHIDA="
if exist "%DADOS%\pasta-das-copias.txt" for /f "usebackq delims=" %%p in ("%DADOS%\pasta-das-copias.txt") do if not defined ESCOLHIDA set "ESCOLHIDA=%%p"
if defined ESCOLHIDA set "DESTINO=%ESCOLHIDA%"
set "LOG=%DADOS%\restauracao.log"
set "CONECTAR=-h 127.0.0.1 -p %PORTA_BANCO% -U cdml"

rem O sistema precisa estar fechado: a troca do banco derruba quem estiver usando.
tasklist /fi "imagename eq CDML.Web.exe" 2>nul | find /i "CDML.Web.exe" >nul
if not errorlevel 1 goto erro_aberto

if not exist "%DESTINO%\cdml-*" goto erro_sem_copias
echo Cópias de segurança em "%DESTINO%" (a mais nova primeiro):
echo.
set "N=0"
for /f "delims=" %%d in ('dir /b /ad /o-n "%DESTINO%\cdml-*"') do call :listar "%%d"
echo.
set "ESCOLHA=1"
set /p "ESCOLHA=Número da cópia (Enter = 1, a mais nova): "
set "NOME="
set "N=0"
for /f "delims=" %%d in ('dir /b /ad /o-n "%DESTINO%\cdml-*"') do call :pegar "%%d"
if not defined NOME goto erro_escolha
set "COPIA=%DESTINO%\%NOME%"
if not exist "%COPIA%\banco.dump" goto erro_copia_incompleta

echo.
echo ATENÇÃO: os dados atuais do CDML neste computador serão trocados pelos da cópia %NOME%.
echo Antes da troca, faço uma cópia do estado de agora; ela aparece nesta lista, se precisar voltar.
set "OK="
set /p "OK=Para continuar, digite SIM e Enter: "
if /i not "%OK%"=="SIM" goto desistiu

if not exist "%DADOS%" mkdir "%DADOS%"
echo Restauração de %NOME% > "%LOG%"

rem Banco: num computador novo, cria; depois, liga.
if exist "%PGDATA%\PG_VERSION" goto banco_existe
echo Preparando o banco de dados...
"%PG%\initdb.exe" -D "%PGDATA%" -U cdml -A trust -E UTF8 --no-locale >> "%LOG%" 2>&1
if errorlevel 1 goto erro_banco
:banco_existe
"%PG%\pg_ctl.exe" status -D "%PGDATA%" >nul 2>&1
if not errorlevel 1 goto banco_ligado
"%PG%\pg_ctl.exe" start -D "%PGDATA%" -l "%DADOS%\banco.log" -o "-p %PORTA_BANCO% -h 127.0.0.1" -w >nul
if errorlevel 1 goto erro_banco
:banco_ligado

echo 1/3 · Restaurando a cópia num banco à parte e conferindo...
"%PG%\dropdb.exe" %CONECTAR% --if-exists cdml_restauracao >> "%LOG%" 2>&1
"%PG%\createdb.exe" %CONECTAR% cdml_restauracao >> "%LOG%" 2>&1
if errorlevel 1 goto erro_restaurar
"%PG%\pg_restore.exe" %CONECTAR% -d cdml_restauracao --no-owner --exit-on-error "%COPIA%\banco.dump" >> "%LOG%" 2>&1
if errorlevel 1 goto erro_restaurar
"%PG%\psql.exe" %CONECTAR% -d cdml_restauracao -tAc "select 1 from pg_tables where tablename = '__EFMigrationsHistory'" | findstr "1" >nul
if errorlevel 1 goto erro_conferir
set "CHAVES_NOVAS=%DADOS%\chaves-da-restauracao"
if exist "%CHAVES_NOVAS%" rd /s /q "%CHAVES_NOVAS%"
if not exist "%COPIA%\chaves" goto chaves_prontas
xcopy "%COPIA%\chaves" "%CHAVES_NOVAS%\" /e /i /q /y >> "%LOG%" 2>&1
if errorlevel 1 goto erro_restaurar
:chaves_prontas

echo 2/3 · Cópia de segurança do estado de agora...
set "ATUAL=0"
"%PG%\psql.exe" %CONECTAR% -d postgres -tAc "select 1 from pg_database where datname = 'cdml'" | findstr "1" >nul
if not errorlevel 1 set "ATUAL=1"
if not "%ATUAL%"=="1" goto trocar
call "%RAIZ%copia-de-seguranca.cmd" fazer
if errorlevel 1 goto erro_copia_de_agora

:trocar
echo 3/3 · Trocando o banco e as chaves...
"%PG%\dropdb.exe" %CONECTAR% --if-exists cdml_antes_da_restauracao >> "%LOG%" 2>&1
if not "%ATUAL%"=="1" goto renomear_novo
rem Conexão que sobrou (o "Nova senha provisoria", um psql aberto) impede a troca: derruba antes.
"%PG%\psql.exe" %CONECTAR% -d postgres -q -tAc "select pg_terminate_backend(pid) from pg_stat_activity where datname = 'cdml' and pid <> pg_backend_pid()" >nul 2>> "%LOG%"
"%PG%\psql.exe" %CONECTAR% -d postgres -v ON_ERROR_STOP=1 -q -c "alter database cdml rename to cdml_antes_da_restauracao" >> "%LOG%" 2>&1
if errorlevel 1 goto erro_trocar
:renomear_novo
"%PG%\psql.exe" %CONECTAR% -d postgres -v ON_ERROR_STOP=1 -q -c "alter database cdml_restauracao rename to cdml" >> "%LOG%" 2>&1
if errorlevel 1 goto erro_trocar_metade
"%PG%\dropdb.exe" %CONECTAR% --if-exists cdml_antes_da_restauracao >> "%LOG%" 2>&1

if not exist "%CHAVES_NOVAS%" goto versao
if exist "%DADOS%\chaves-antes-da-restauracao" rd /s /q "%DADOS%\chaves-antes-da-restauracao"
if exist "%DADOS%\chaves" ren "%DADOS%\chaves" "chaves-antes-da-restauracao"
ren "%CHAVES_NOVAS%" "chaves"
if errorlevel 1 goto erro_chaves
if exist "%DADOS%\chaves-antes-da-restauracao" rd /s /q "%DADOS%\chaves-antes-da-restauracao"

:versao
rem O banco volta na versão da cópia; o "Iniciar CDML" compara com a do pacote e, se for outra, faz a cópia e atualiza.
if exist "%DADOS%\versao-do-banco.txt" del "%DADOS%\versao-do-banco.txt"
if exist "%COPIA%\VERSAO.txt" copy /y "%COPIA%\VERSAO.txt" "%DADOS%\versao-do-banco.txt" >nul

echo.
echo Pronto: o CDML voltou para a cópia %NOME%.
echo Abra o "Iniciar CDML.bat". Se a cópia é de antes de uma troca de senha, vale a senha daquela época.
goto pausa

:listar
set /a N+=1
rem cdml-AAAA-MM-DD_HHMMSS vira "DD/MM/AAAA HH:MM · versão X" (a versão vem do VERSAO.txt da cópia).
set "D=%~1"
set "VER="
if exist "%DESTINO%\%~1\VERSAO.txt" set /p VER=<"%DESTINO%\%~1\VERSAO.txt"
set "QUANDO=%D:~13,2%/%D:~10,2%/%D:~5,4% %D:~16,2%:%D:~18,2%"
if defined VER echo   %N%. %QUANDO% · versão %VER%
if not defined VER echo   %N%. %QUANDO%
goto :eof
:pegar
set /a N+=1
if "%N%"=="%ESCOLHA%" set "NOME=%~1"
goto :eof

:erro_aberto
echo O CDML está aberto. Feche a janela do "Iniciar CDML" e rode este de novo.
goto pausa
:erro_sem_copias
echo Não achei nenhuma cópia de segurança em "%DESTINO%".
echo Se elas estão num pendrive ou no OneDrive, escreva o caminho da pasta em "%DADOS%\pasta-das-copias.txt".
goto pausa
:erro_escolha
echo Não há cópia com o número "%ESCOLHA%". Nada foi mudado.
goto pausa
:erro_copia_incompleta
echo A cópia %NOME% está incompleta (falta o banco.dump). Escolha outra. Nada foi mudado.
goto pausa
:desistiu
echo Nada foi mudado.
goto pausa
:erro_banco
echo Não consegui ligar o banco. O detalhe está em "%DADOS%\banco.log" e em "%LOG%". Nada foi mudado.
goto pausa
:erro_restaurar
echo Não consegui restaurar a cópia %NOME%. O detalhe está em "%LOG%". O banco atual não foi mexido.
"%PG%\dropdb.exe" %CONECTAR% --if-exists cdml_restauracao >nul 2>&1
goto pausa
:erro_conferir
echo A cópia %NOME% abriu, mas não tem as tabelas do CDML. O banco atual não foi mexido.
"%PG%\dropdb.exe" %CONECTAR% --if-exists cdml_restauracao >nul 2>&1
goto pausa
:erro_copia_de_agora
echo Sem a cópia do estado de agora, não troco nada. O banco atual não foi mexido.
"%PG%\dropdb.exe" %CONECTAR% --if-exists cdml_restauracao >nul 2>&1
goto pausa
:erro_trocar
echo Não consegui trocar o banco (alguém ainda está usando?). O detalhe está em "%LOG%". O banco atual não foi mexido.
goto pausa
:erro_trocar_metade
rem O atual já tinha virado cdml_antes_da_restauracao: devolve o nome.
"%PG%\psql.exe" %CONECTAR% -d postgres -q -c "alter database cdml_antes_da_restauracao rename to cdml" >> "%LOG%" 2>&1
echo Não consegui trocar o banco. O detalhe está em "%LOG%". O banco atual voltou como estava.
goto pausa
:erro_chaves
if exist "%DADOS%\chaves-antes-da-restauracao" ren "%DADOS%\chaves-antes-da-restauracao" "chaves"
echo O banco foi restaurado, mas não consegui trocar a pasta das chaves. O detalhe está em "%LOG%".
echo Feche programas que usem "%DADOS%" e rode este de novo com a mesma cópia.
goto pausa

:pausa
pause
endlocal
