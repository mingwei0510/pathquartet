@echo off
setlocal
pushd "%~dp0" || exit /b 1
set "fx=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319"
if not exist "%fx%\csc.exe" set "fx=%SystemRoot%\Microsoft.NET\Framework\v4.0.30319"
if not exist "%fx%\csc.exe" (
  echo The .NET Framework C# compiler was not found.
  exit /b 1
)
if not exist out mkdir out
set "common=/nologo /optimize+ /warnaserror+ /codepage:65001 /utf8output /win32icon:src\PathQuartet.ico /reference:System.Web.Extensions.dll src\Quartet.cs src\Runner.cs src\Reports.cs"
set "ui=/lib:%fx%\WPF /reference:WindowsBase.dll,PresentationCore.dll,PresentationFramework.dll,System.Xaml.dll,System.Windows.Forms.dll /resource:src\Window.xaml,Window.xaml src\Desktop.cs"
"%fx%\csc.exe" /target:exe /out:out\pq-run.exe %common% src\Cli.cs || exit /b 1
"%fx%\csc.exe" /target:winexe /out:out\PathQuartet.exe %common% %ui% || exit /b 1
if /i "%~1"=="test" (
  "%fx%\csc.exe" /target:exe /main:PathQuartet.Tests /out:out\Tests.exe %common% %ui% tests\Tests.cs || exit /b 1
  out\Tests.exe || exit /b 1
)
popd
echo Build complete.
exit /b 0
