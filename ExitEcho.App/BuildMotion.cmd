@echo off
setlocal
set "VCSEARCH=%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe"
if not exist "%VCSEARCH%" exit /b 0
for /f "usebackq tokens=*" %%i in (`"%VCSEARCH%" -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath`) do set "DEVTOOLS=%%i"
if not defined DEVTOOLS exit /b 0
call "%DEVTOOLS%\VC\Auxiliary\Build\vcvars64.bat" >nul
if errorlevel 1 exit /b 1
if not exist "%~1" mkdir "%~1"
pushd "%~1"
cl.exe /nologo /O2 /MT /EHsc /std:c++20 /guard:cf /LD "%~dp0Scene.cpp" /link delayimp.lib /delayload:d3d11.dll /delayload:dcomp.dll /out:ExitEcho.Motion.dll /guard:cf
set "STATUS=%ERRORLEVEL%"
popd
exit /b %STATUS%
