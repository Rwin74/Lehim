@echo off
rem Windows'un kendi C# derleyicisini kullanir: ek kurulum, paket ya da hazir ikili dosya gerekmez.
rem Uses the C# compiler that ships with Windows. No SDK, packages or prebuilt binaries needed.
setlocal EnableDelayedExpansion
cd /d "%~dp0\.."
set "FW=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319"
if not exist build mkdir build
set "REFS=/r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Management.dll /r:System.Xml.dll /r:System.Xaml.dll /r:System.Web.Extensions.dll /r:WindowsBase.dll /r:PresentationCore.dll /r:PresentationFramework.dll"
set CSC="%FW%\csc.exe" /nologo /codepage:65001 /warn:3 /lib:"%FW%","%FW%\WPF" %REFS%

rem GitHub Actions'ta deponun adresi programa islenir.
set "REPO=src\Repo.cs"
if not defined GITHUB_REPOSITORY goto fonts
>build\Repo.cs echo namespace Lehim { static class Repo { public const string Path = "%GITHUB_REPOSITORY%"; } }
set "REPO=build\Repo.cs"

:fonts
%CSC% /target:exe /out:build\PackFonts.exe tools\PackFonts.cs || goto fail
build\PackFonts.exe assets\fonts build\Lehim.g.resources || goto fail

set "RES=/resource:src\UI\Theme.xaml,Theme.xaml /resource:src\UI\MainWindow.xaml,MainWindow.xaml /resource:build\Lehim.g.resources,Lehim.g.resources /resource:assets\vendors.json,vendors.json"
for %%f in (assets\lang\*.json) do set "RES=!RES! /resource:%%f,lang.%%~nxf"

%CSC% /target:winexe /optimize+ /win32icon:assets\Lehim.ico /win32manifest:src\Lehim.manifest /out:build\Lehim.exe %RES% src\Program.cs %REPO% src\Core\*.cs src\UI\*.cs || goto fail
%CSC% /target:exe /out:build\Testler.exe %REPO% src\Core\*.cs tests\FakePlatform.cs tests\Tests.cs || goto fail
echo.
echo build\Lehim.exe ve build\Testler.exe hazir.
exit /b 0

:fail
echo.
echo Derleme basarisiz.
exit /b 1
