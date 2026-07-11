@echo off
setlocal
set "ROOT=%~dp0.."
call "%~dp0build.cmd"
if errorlevel 1 exit /b %ERRORLEVEL%
"%ROOT%\artifacts\x64\Release\MonoAudio.Native.Tests.exe"
if errorlevel 1 exit /b %ERRORLEVEL%
dotnet run --project "%ROOT%\tests\MonoAudio.Core.Tests\MonoAudio.Core.Tests.csproj" -c Release --no-build
exit /b %ERRORLEVEL%
