@echo off
rem Makes Culprit.exe with the C# compiler that comes with Windows. You don't have to install anything.
rem   build          makes out\Culprit.exe
rem   build test     makes it, and runs the tests
setlocal
cd /d "%~dp0"
set NET=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319
if not exist "%NET%\csc.exe" echo The compiler isn't where it should be: %NET%\csc.exe & exit /b 1
if not exist out mkdir out
set REFS=/r:"%NET%\WPF\PresentationCore.dll" /r:"%NET%\WPF\PresentationFramework.dll" /r:"%NET%\WPF\WindowsBase.dll" /r:"%NET%\WPF\UIAutomationTypes.dll" /r:"%NET%\WPF\System.Speech.dll" /r:"%NET%\System.Xaml.dll" /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll
set FILES=/resource:src\Look.xaml,Look.xaml /resource:src\icon.ico,icon.ico
"%NET%\csc.exe" /nologo /warn:4 /warnaserror /optimize+ /platform:x64 /target:winexe /main:Culprit.Program /win32icon:src\icon.ico /win32manifest:src\app.manifest %FILES% %REFS% /out:out\Culprit.exe src\*.cs || exit /b 1
echo Made out\Culprit.exe
if /i not "%~1"=="test" exit /b 0
"%NET%\csc.exe" /nologo /warn:4 /optimize+ /platform:x64 /target:exe /out:out\Hog.exe tests\hog\Hog.cs || exit /b 1
"%NET%\csc.exe" /nologo /warn:4 /optimize+ /platform:x64 /target:exe /main:Tests.Run /win32manifest:src\app.manifest %FILES% %REFS% /out:out\Tests.exe src\*.cs tests\*.cs || exit /b 1
out\Tests.exe %2 %3 %4
