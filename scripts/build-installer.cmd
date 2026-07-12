@echo off
setlocal
set "ROOT=%~dp0.."
set "INSTALLER=%ROOT%\installer"
set "STAGING=%INSTALLER%\staging"
set "APP_OUT=%ROOT%\src\MonoAudio.App\bin\x64\Release\net10.0-windows10.0.19041.0\win-x64\publish"

call "%ROOT%\scripts\build.cmd"
if errorlevel 1 exit /b %ERRORLEVEL%

echo Publishing a self-contained application...
dotnet publish "%ROOT%\src\MonoAudio.App\MonoAudio.App.csproj" -c Release -r win-x64 --self-contained true -p:Platform=x64 --no-restore
if errorlevel 1 exit /b %ERRORLEVEL%

if not exist "%APP_OUT%\MonoAudio.App.exe" (
  echo ERROR: Build output not found at %APP_OUT%
  exit /b 1
)

where ISCC >nul 2>&1
if errorlevel 1 (
  echo ERROR: Inno Setup compiler ISCC was not found in PATH.
  exit /b 1
)

mkdir "%STAGING%\app" 2>nul
mkdir "%INSTALLER%\output" 2>nul

echo Staging Mono Audio files...
robocopy "%APP_OUT%" "%STAGING%\app" /MIR /XF *.pdb /NFL /NDL /NJH /NJS /nc /ns /np >nul
if errorlevel 8 exit /b %ERRORLEVEL%

echo Building installer...
pushd "%INSTALLER%"
ISCC "MonoAudio.iss"
set "BUILD_RESULT=%ERRORLEVEL%"
popd
exit /b %BUILD_RESULT%
