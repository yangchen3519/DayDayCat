@echo off
setlocal
cd /d "%~dp0.."
set "fx=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319"
if not exist "%fx%\csc.exe" set "fx=%SystemRoot%\Microsoft.NET\Framework\v4.0.30319"
"%fx%\csc.exe" /nologo /optimize+ /codepage:65001 /out:tests\PlannerChecks.exe ^
  /reference:System.Security.dll /reference:System.Web.Extensions.dll Store.cs tests\PlannerChecks.cs
if errorlevel 1 exit /b 1
tests\PlannerChecks.exe
if errorlevel 1 exit /b 1
call build.cmd test
if errorlevel 1 exit /b 1
tests\WidgetChecks.exe %*
exit /b %errorlevel%
