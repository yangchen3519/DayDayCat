@echo off
setlocal
cd /d "%~dp0.."
set "fx=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319"
if not exist "%fx%\csc.exe" set "fx=%SystemRoot%\Microsoft.NET\Framework\v4.0.30319"
if not exist "build\tests\" mkdir "build\tests" || exit /b 1
"%fx%\csc.exe" /nologo /optimize+ /codepage:65001 /out:build\tests\PlannerChecks.exe ^
  /reference:System.Security.dll /reference:System.Web.Extensions.dll /reference:System.Net.Http.dll /reference:System.Runtime.Serialization.dll ^
  src\planner\Store.cs src\models\ModelSettings.cs src\models\ModelClient.cs tests\ApiChecks.cs tests\PlannerChecks.cs
if errorlevel 1 exit /b 1
build\tests\PlannerChecks.exe
if errorlevel 1 exit /b 1
call build.cmd test
if errorlevel 1 exit /b 1
build\tests\WidgetChecks.exe %*
exit /b %errorlevel%
