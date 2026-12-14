@echo off
chcp 65001 >nul
cd /d "%~dp0"
for /f "tokens=3" %%v in ('findstr /r /c:"^#define MyAppVersion" Clipora.iss') do set "VER=%%~v"
if not defined VER ( echo ERRO: versao nao encontrada em Clipora.iss. & pause & exit /b 1 )
set LOG=%~dp0gerar-instalador.log
echo Gerando o instalador de distribuição do Clipora... > "%LOG%"
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0build.ps1" -UpdatePublicKey "%~dp0scripts\update-public.xml" >> "%LOG%" 2>&1
if errorlevel 1 ( echo ERRO na compilacao. >> "%LOG%" & echo Falhou a compilacao. Veja gerar-instalador.log & pause & exit /b 1 )
echo Compilado: Clipora.exe >> "%LOG%"
set ISCC=
if exist "%ProgramFiles(x86)%\Inno Setup 6\ISCC.exe" set "ISCC=%ProgramFiles(x86)%\Inno Setup 6\ISCC.exe"
if not defined ISCC if exist "%ProgramFiles%\Inno Setup 6\ISCC.exe" set "ISCC=%ProgramFiles%\Inno Setup 6\ISCC.exe"
if not defined ISCC if exist "%LocalAppData%\Programs\Inno Setup 6\ISCC.exe" set "ISCC=%LocalAppData%\Programs\Inno Setup 6\ISCC.exe"
if not defined ISCC ( echo ERRO: Inno Setup 6 nao encontrado. >> "%LOG%" & pause & exit /b 1 )
"%ISCC%" /Q Clipora.iss >> "%LOG%" 2>&1
if errorlevel 1 ( echo ERRO no instalador. >> "%LOG%" & echo Falhou o instalador. Veja gerar-instalador.log & pause & exit /b 1 )
echo OK: Output\Clipora-%VER%-Setup.exe >> "%LOG%"
echo Pronto! Output\Clipora-%VER%-Setup.exe
timeout /t 3 >nul
