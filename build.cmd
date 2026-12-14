@echo off
setlocal
cd /d "%~dp0"
set "fx=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319"
if not exist "%fx%\csc.exe" set "fx=%SystemRoot%\Microsoft.NET\Framework\v4.0.30319"
set "target=/target:winexe /out:DayDayUP.exe"
if /i "%~1"=="test" set "target=/target:exe /out:tests\WidgetChecks.exe /main:DayDayUP.Widget tests\WidgetChecks.cs"
"%fx%\csc.exe" /nologo %target% /platform:anycpu /optimize+ /codepage:65001 ^
  /win32icon:DayDayUP.ico /resource:Alpine.png /resource:Theme.xaml /resource:Cats\Toys.png ^
  /resource:Cats\Calico.png /resource:Cats\Ragdoll.png /resource:Cats\Siamese.png /resource:Cats\Tabby.png ^
  /resource:Cats\Blue.png /resource:Cats\Ginger.png /resource:Cats\Tuxedo.png /resource:Cats\Black.png /resource:Cats\Bangs.png ^
  /resource:Cats\Actions1.png /resource:Cats\Actions2.png /resource:Cats\Actions3.png ^
  /resource:Cats\Knock1.png /resource:Cats\Knock2.png /resource:Cats\Pounce1.png /resource:Cats\Pounce2.png ^
  /reference:"%fx%\WPF\PresentationFramework.dll" /reference:"%fx%\WPF\PresentationCore.dll" ^
  /reference:"%fx%\WPF\WindowsBase.dll" /reference:System.Xaml.dll /reference:System.Security.dll ^
  /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Net.Http.dll ^
  /reference:System.Web.Extensions.dll /reference:System.Core.dll ^
  Store.cs OpenAI.cs Desktop.cs Calendar.cs Panels.cs Cat.cs CatMotion.cs CatToys.cs
exit /b %errorlevel%
