@echo off
setlocal EnableDelayedExpansion
cd /d "%~dp0"
set "fx=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319"
if not exist "%fx%\csc.exe" set "fx=%SystemRoot%\Microsoft.NET\Framework\v4.0.30319"
set "target=/target:winexe /out:DayDayCat.exe"
if /i "%~1"=="staged" set "target=/target:winexe /out:DayDayCat.next.exe"
if /i "%~1"=="test" set "target=/target:exe /out:tests\WidgetChecks.exe /main:DayDayCat.Widget tests\WidgetChecks.cs"
set "films="
set "assets=Films"
if /i "%~2"=="illustrated" set "assets=IllustratedFilms"
for %%D in (Calico Ragdoll Siamese Tabby Blue Ginger Tuxedo Black Bangs) do (
  for %%G in (Blink Pet Eat Wand Ball Stretch Wash Nap Knock) do set "films=!films! /resource:!assets!\%%D\%%G.gif,%%D.%%G.gif"
)
"%fx%\csc.exe" /nologo %target% /platform:anycpu /optimize+ /codepage:65001 ^
  /win32icon:DayDayCat.ico /resource:Alpine.png /resource:Theme.xaml !films! ^
  /reference:"%fx%\WPF\PresentationFramework.dll" /reference:"%fx%\WPF\PresentationCore.dll" ^
  /reference:"%fx%\WPF\WindowsBase.dll" /reference:System.Xaml.dll /reference:System.Security.dll ^
  /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Net.Http.dll ^
  /reference:System.Web.Extensions.dll /reference:System.Core.dll ^
  Store.cs ModelSettings.cs ModelClient.cs Desktop.cs Calendar.cs Panels.cs Cat.cs CatMotion.cs
exit /b %errorlevel%
