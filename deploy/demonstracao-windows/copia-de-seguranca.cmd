@echo off
rem Cópia de segurança do banco da demonstração e da pasta das chaves. Chamado pelos outros .bat:
rem   copia-de-seguranca.cmd fazer    faz agora
rem   copia-de-seguranca.cmd diaria   faz só se ainda não houver cópia de hoje
rem Sai com 0 quando a cópia ficou pronta e conferida (ou já havia a de hoje) e com 1 quando falhou.
rem Cada cópia é uma pasta cdml-AAAA-MM-DD_HHMMSS com banco.dump (pg_dump), chaves\ e VERSAO.txt. Ficam as 30 mais novas.
rem A pasta padrão é %LOCALAPPDATA%\CDML-demonstracao\copias. Para guardar fora deste computador (pendrive, OneDrive),
rem escreva o caminho da pasta na primeira linha de %LOCALAPPDATA%\CDML-demonstracao\pasta-das-copias.txt.
setlocal EnableExtensions
set "RAIZ=%~dp0"
set "PG=%RAIZ%postgres\bin"
set "DADOS=%LOCALAPPDATA%\CDML-demonstracao"
set "PORTA_BANCO=54329"
set "MANTER=30"
set "DESTINO=%DADOS%\copias"
set "ESCOLHIDA="
if exist "%DADOS%\pasta-das-copias.txt" for /f "usebackq delims=" %%p in ("%DADOS%\pasta-das-copias.txt") do if not defined ESCOLHIDA set "ESCOLHIDA=%%p"
if defined ESCOLHIDA set "DESTINO=%ESCOLHIDA%"
set "LOG=%DADOS%\copia-de-seguranca.log"

rem A data pelo PowerShell: o %date% do cmd muda de formato com o idioma do Windows.
set "CARIMBO="
for /f %%t in ('powershell -NoProfile -Command "Get-Date -Format yyyy-MM-dd_HHmmss"') do set "CARIMBO=%%t"
if not defined CARIMBO goto erro_data
set "HOJE=%CARIMBO:~0,10%"

if not exist "%DESTINO%" mkdir "%DESTINO%" >nul 2>&1
if not exist "%DESTINO%" goto erro_destino

if /i not "%~1"=="diaria" goto fazer
if exist "%DESTINO%\cdml-%HOJE%_*" goto ja_tem
:fazer

echo Fazendo a cópia de segurança em "%DESTINO%"...
rem Monta numa pasta "parcial-" e só dá o nome final depois de conferir: uma cópia pela metade nunca parece pronta.
set "NOME=cdml-%CARIMBO%"
set "PARCIAL=%DESTINO%\parcial-%NOME%"
if exist "%PARCIAL%" rd /s /q "%PARCIAL%"
mkdir "%PARCIAL%" >nul 2>&1
if not exist "%PARCIAL%" goto erro_destino

echo [%CARIMBO%] pg_dump > "%LOG%"
"%PG%\pg_dump.exe" -h 127.0.0.1 -p %PORTA_BANCO% -U cdml -d cdml -Fc -f "%PARCIAL%\banco.dump" 2>> "%LOG%"
if errorlevel 1 goto erro_copia
rem Conferência: o pg_restore lê o arquivo inteiro e joga fora o resultado. O "--list" só lê o índice do começo e
rem aceita arquivo cortado; a leitura completa recusa (conferido com um arquivo truncado).
"%PG%\pg_restore.exe" -f NUL "%PARCIAL%\banco.dump" 2>> "%LOG%"
if errorlevel 1 goto erro_copia
rem As chaves guardam o que o sistema cifra (o aplicativo autenticador de cada pessoa): sem elas, o banco volta sem abrir isso.
if not exist "%DADOS%\chaves" goto sem_chaves
xcopy "%DADOS%\chaves" "%PARCIAL%\chaves\" /e /i /q /y > nul 2>> "%LOG%"
if errorlevel 1 goto erro_copia
:sem_chaves
if exist "%RAIZ%VERSAO.txt" copy /y "%RAIZ%VERSAO.txt" "%PARCIAL%\VERSAO.txt" > nul
ren "%PARCIAL%" "%NOME%"
if errorlevel 1 goto erro_copia

rem Guarda as 30 mais novas (o nome tem a data, então a ordem do nome é a ordem do tempo).
for /f "skip=%MANTER% delims=" %%d in ('dir /b /ad /o-n "%DESTINO%\cdml-*" 2^>nul') do rd /s /q "%DESTINO%\%%d"

echo Cópia de segurança pronta e conferida: "%DESTINO%\%NOME%"
endlocal & exit /b 0

:ja_tem
echo A cópia de segurança de hoje já existe em "%DESTINO%".
endlocal & exit /b 0

:erro_data
echo Não consegui ler a data do Windows pelo PowerShell. A cópia de segurança não foi feita.
endlocal & exit /b 1

:erro_destino
echo Não consegui usar a pasta das cópias: "%DESTINO%".
echo Se ela é um pendrive ou o OneDrive, confira se está ligado. O caminho fica em "%DADOS%\pasta-das-copias.txt".
endlocal & exit /b 1

:erro_copia
if exist "%PARCIAL%" rd /s /q "%PARCIAL%"
echo A cópia de segurança FALHOU. O detalhe está em "%LOG%".
endlocal & exit /b 1
