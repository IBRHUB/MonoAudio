@echo off
setlocal
set "ROOT=%~dp0.."
call "%~dp0build.cmd"
if errorlevel 1 exit /b %ERRORLEVEL%
"%ROOT%\artifacts\x64\Release\MonoAudio.Dsp.Tests.exe"
if errorlevel 1 exit /b %ERRORLEVEL%
"%ROOT%\artifacts\x64\Release\MonoAudio.Native.Tests.exe"
if errorlevel 1 exit /b %ERRORLEVEL%
"%ROOT%\artifacts\x64\Release\MonoAudio.TestHost.exe" selftest "%ROOT%\artifacts\test-assets"
exit /b %ERRORLEVEL%
