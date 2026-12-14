@echo off
setlocal
cd /d "%~dp0"
set "fx=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319"
if not exist "%fx%\csc.exe" set "fx=%SystemRoot%\Microsoft.NET\Framework\v4.0.30319"
"%fx%\csc.exe" /nologo /target:winexe /platform:anycpu /optimize+ /codepage:65001 ^
  /out:DayDayUP.exe /win32icon:DayDayUP.ico /resource:Alpine.png /resource:Kitten.png /resource:Theme.xaml ^
  /reference:"%fx%\WPF\PresentationFramework.dll" /reference:"%fx%\WPF\PresentationCore.dll" ^
  /reference:"%fx%\WPF\WindowsBase.dll" /reference:System.Xaml.dll /reference:System.Security.dll ^
  /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Net.Http.dll ^
  /reference:System.Web.Extensions.dll /reference:System.Core.dll ^
  Store.cs OpenAI.cs Desktop.cs Calendar.cs Panels.cs Cat.cs
exit /b %errorlevel%
