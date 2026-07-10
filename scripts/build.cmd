@echo off
setlocal
set "ROOT=%~dp0.."
tasklist /FI "IMAGENAME eq MonoAudio.App.exe" 2>nul | find /I "MonoAudio.App.exe" >nul
if not errorlevel 1 (
  echo ERROR: Mono Audio is running. Choose Exit from its tray menu, then build again.
  exit /b 2
)
set "VSWHERE=%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe"
if not exist "%VSWHERE%" (
  echo ERROR: Visual Studio Installer vswhere.exe was not found.
  exit /b 1
)
for /f "usebackq tokens=*" %%i in (`"%VSWHERE%" -latest -products * -requires Microsoft.Component.MSBuild -find MSBuild\**\Bin\MSBuild.exe`) do set "MSBUILD=%%i"
if not defined MSBUILD (
  echo ERROR: MSBuild was not found.
  exit /b 1
)
"%MSBUILD%" "%ROOT%\MonoAudio.sln" /m /restore /p:Configuration=Release /p:Platform=x64 /v:minimal
if errorlevel 1 exit /b %ERRORLEVEL%
where dotnet >nul 2>nul
if errorlevel 1 (
  echo ERROR: .NET SDK was not found.
  exit /b 1
)
dotnet build "%ROOT%\src\MonoAudio.App\MonoAudio.App.csproj" -c Release -p:Platform=x64
exit /b %ERRORLEVEL%
