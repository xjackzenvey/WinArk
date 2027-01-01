@echo off
setlocal
set "VCROOT=%~dp0..\obj\BuildTools\Contents\VC\Tools\MSVC"
if defined VCToolsInstallDir set "VC=%VCToolsInstallDir%"
if not defined VC if exist "%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe" (
    for /f "usebackq delims=" %%V in (`"%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath`) do set "VCROOT=%%V\VC\Tools\MSVC"
)
if not defined VC for /d %%V in ("%VCROOT%\*") do if exist "%%V\bin\Hostx64\x64\cl.exe" set "VC=%%V"
if not defined VC (
    echo MSVC x64 required. Install Visual Studio Desktop development with C++.
    exit /b 1
)
for /f "tokens=2,*" %%A in ('reg query "HKLM\SOFTWARE\Microsoft\Windows Kits\Installed Roots" /v KitsRoot10') do set "KITS=%%B"
for /d %%S in ("%KITS%Include\10.*") do if exist "%%S\cppwinrt\winrt\Windows.UI.Xaml.h" set "SDK=%%~nxS"
if not defined SDK (
    echo Windows SDK with C++/WinRT required.
    exit /b 1
)
set "HEADERS=%KITS%Include\%SDK%"
set "INCLUDE=%VC%\include;%HEADERS%\ucrt;%HEADERS%\shared;%HEADERS%\um;%HEADERS%\winrt;%HEADERS%\cppwinrt"
set "LIB=%VC%\lib\x64;%KITS%Lib\%SDK%\ucrt\x64;%KITS%Lib\%SDK%\um\x64"
set "PATH=%VC%\bin\Hostx64\x64;%PATH%"
if not exist "%~1" mkdir "%~1"
if /i "%~2"=="launcher" goto launcher
if /i "%~2"=="monitor" goto monitor
cl.exe /nologo /utf-8 /std:c++20 /W4 /EHsc /MT /O2 /LD /guard:cf /permissive- /DUNICODE /D_UNICODE /DNOMINMAX /DWIN32_LEAN_AND_ME "%~dp0TaskbarVisual.cpp" "/Fo%~1\TaskbarVisual.obj" /link /NODEFAULTLIB:oldnames.lib "/IMPLIB:%~1\TaskbarVisual.lib" /EXPORT:DllGetClassObject,PRIVATE /EXPORT:DllCanUnloadNow,PRIVATE /GUARD:CF /DYNAMICBASE /NXCOMPAT "/OUT:%~1\WinArk.TaskbarVisual.dll" windowsapp.lib user32.lib ole32.lib oleaut32.lib
exit /b %errorlevel%

:launcher
cl.exe /nologo /utf-8 /std:c++20 /W4 /EHsc /MT /O2 /LD /guard:cf /permissive- /DUNICODE /D_UNICODE /DNOMINMAX /DWIN32_LEAN_AND_ME "%~dp0LauncherGlass.cpp" "/Fo%~1\LauncherGlass.obj" /link /NODEFAULTLIB:oldnames.lib "/IMPLIB:%~1\LauncherGlass.lib" /GUARD:CF /DYNAMICBASE /NXCOMPAT "/OUT:%~1\WinArk.LauncherGlass.dll" windowsapp.lib dwmapi.lib CoreMessaging.lib user32.lib ole32.lib
exit /b %errorlevel%

:monitor
cl.exe /nologo /utf-8 /std:c++20 /W4 /EHsc /MT /O2 /LD /guard:cf /permissive- /DUNICODE /D_UNICODE /DNOMINMAX /DWIN32_LEAN_AND_ME "%~dp0Monitor.cpp" "/Fo%~1\Monitor.obj" /link /NODEFAULTLIB:oldnames.lib "/IMPLIB:%~1\WinArk.Monitor.lib" /GUARD:CF /DYNAMICBASE /NXCOMPAT "/OUT:%~1\WinArk.Monitor.dll" dxcore.lib gdi32.lib
exit /b %errorlevel%
