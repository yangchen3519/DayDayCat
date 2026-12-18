@echo off
setlocal EnableDelayedExpansion
cd /d "%~dp0"
set "fx=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319"
if not exist "%fx%\csc.exe" set "fx=%SystemRoot%\Microsoft.NET\Framework\v4.0.30319"
if /i "%~1"=="tools" (
  if not exist "build\tools\" mkdir "build\tools" || exit /b 1
  for %%T in (VideoFrames RestingClip) do (
    "%fx%\csc.exe" /nologo /optimize+ /codepage:65001 /reference:System.Drawing.dll /out:build\tools\%%T.exe tools\%%T.cs
    if errorlevel 1 exit /b 1
  )
  "%fx%\csc.exe" /nologo /optimize+ /codepage:65001 /reference:System.Drawing.dll /out:build\tools\PackMotion.exe tools\PackMotion.cs tools\RemasterMotion.cs || exit /b 1
  exit /b 0
)
set "target=/target:winexe /out:DayDayCat.exe"
if /i "%~1"=="lite" (
  if not exist "build\lite\" mkdir "build\lite" || exit /b 1
  if not exist "build\tools\" mkdir "build\tools" || exit /b 1
  "%fx%\csc.exe" /nologo /optimize+ /codepage:65001 /out:build\tools\PackCats.exe tools\PackCats.cs || exit /b 1
  build\tools\PackCats.exe || exit /b 1
  set "target=/target:winexe /out:build\lite\DayDayCat.exe /resource:build\packs.index,packs.index"
)
if /i "%~1"=="stage" (
  if not exist "build\stage\" mkdir "build\stage" || exit /b 1
  set "target=/target:winexe /out:build\stage\DayDayCat.exe"
)
if /i "%~1"=="test" (
  if not exist "build\tests\" mkdir "build\tests" || exit /b 1
  set "target=/target:exe /out:build\tests\WidgetChecks.exe /main:DayDayCat.Widget tests\WidgetChecks.cs"
)
if /i "%~1"=="testlite" (
  call build.cmd lite || exit /b 1
  if not exist "build\tests\lite\" mkdir "build\tests\lite" || exit /b 1
  set "target=/target:exe /out:build\tests\lite\LiteChecks.exe /resource:build\packs.index,packs.index /main:DayDayCat.Widget tests\LiteChecks.cs"
)
if /i "%~1"=="perf" (
  if not exist "build\tests\" mkdir "build\tests" || exit /b 1
  set "target=/target:exe /out:build\tests\PerformanceChecks.exe /main:DayDayCat.Widget tests\PerformanceChecks.cs"
)
set "films="
for %%D in (Calico Ragdoll Siamese Tabby Blue Ginger Tuxedo Black Bangs) do (
  set "films=!films! /resource:assets\motion\%%D\Rest.png,%%D.Rest.png"
  set "embed=yes"
  if /i "%~1"=="lite" if not "%%D"=="Calico" set "embed="
  if /i "%~1"=="testlite" if not "%%D"=="Calico" set "embed="
  if defined embed for %%G in (Blink Pet Eat Wand Ball Stretch Wash Nap Knock) do set "films=!films! /resource:assets\motion\%%D\%%G.motion,%%D.%%G.motion"
)
"%fx%\csc.exe" /nologo %target% /platform:anycpu /optimize+ /codepage:65001 ^
  /win32icon:assets\ui\DayDayCat.ico /resource:assets\ui\Alpine.png,Alpine.png /resource:assets\ui\Theme.xaml,Theme.xaml !films! ^
  /reference:"%fx%\WPF\PresentationFramework.dll" /reference:"%fx%\WPF\PresentationCore.dll" ^
  /reference:"%fx%\WPF\WindowsBase.dll" /reference:System.Xaml.dll /reference:System.Security.dll ^
  /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Net.Http.dll /reference:System.Runtime.Serialization.dll ^
  /reference:System.Web.Extensions.dll /reference:System.Core.dll ^
  src\planner\Store.cs src\planner\Calendar.cs src\planner\Todos.cs src\planner\Scheduling.cs src\models\ModelSettings.cs src\models\ModelClient.cs ^
  src\desktop\Desktop.cs src\desktop\Panels.cs src\pet\Cat.cs src\pet\CatMotion.cs src\pet\MotionFrames.cs src\pet\CatPacks.cs
if errorlevel 1 exit /b 1
if /i "%~1"=="testlite" build\tests\lite\LiteChecks.exe
if /i "%~1"=="perf" build\tests\PerformanceChecks.exe
exit /b %errorlevel%
