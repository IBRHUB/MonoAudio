@echo off
setlocal
set "ROOT=%~dp0.."
tasklist /FI "IMAGENAME eq MonoAudio.App.exe" | find /I "MonoAudio.App.exe" >nul && taskkill /F /IM "MonoAudio.App.exe" >nul 2>&1
if not errorlevel 1 (
  echo ERROR: Mono Audio is running. Choose Exit from the tray menu, then build again.
  exit /b 2
)
set "VSWHERE=%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe"
for /f "usebackq tokens=*" %%i in (`"%VSWHERE%" -latest -products * -requires Microsoft.Component.MSBuild -find MSBuild\**\Bin\MSBuild.exe`) do set "MSBUILD=%%i"
if not defined MSBUILD (
  echo ERROR: MSBuild was not found.
  exit /b 1
)
"%MSBUILD%" "%ROOT%\tests\MonoAudio.Native.Tests\MonoAudio.Native.Tests.vcxproj" /m /restore /p:Configuration=Release /p:Platform=x64 /v:minimal
if errorlevel 1 exit /b %ERRORLEVEL%
dotnet build "%ROOT%\tests\MonoAudio.Core.Tests\MonoAudio.Core.Tests.csproj" -c Release
if errorlevel 1 exit /b %ERRORLEVEL%
rem Keep the development build self-contained so it can run without the Windows App Runtime installer.
dotnet build "%ROOT%\src\MonoAudio.App\MonoAudio.App.csproj" -c Release -p:Platform=x64 -p:WindowsAppSDKSelfContained=true
exit /b %ERRORLEVEL%
