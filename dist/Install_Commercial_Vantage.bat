@echo off
setlocal EnableExtensions DisableDelayedExpansion
title Commercial Vantage Installer
rem Keep the complete extracted Lenovo package in the current user's Downloads.
set "PACKAGE_NAME=LenovoCommercialVantage_20.2606.24.0.20260917014203"
set "CV_SCRIPT=%~f0"
if /i "%~1"=="--elevated" (
    set "CV_PACKAGE=%~2"
    goto verify_admin
)

set "CV_DOWNLOADS=%USERPROFILE%\Downloads"
for /f "usebackq delims=" %%D in (`powershell.exe -NoLogo -NoProfile -Command "$p=Get-ItemPropertyValue -LiteralPath 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders' -Name '{374DE290-123F-4565-9164-39C4925E467B}' -ErrorAction SilentlyContinue; if($p){[Environment]::ExpandEnvironmentVariables($p)}" 2^>nul`) do set "CV_DOWNLOADS=%%D"
set "CV_PACKAGE=%CV_DOWNLOADS%\%PACKAGE_NAME%"
if not exist "%CV_PACKAGE%\VantageInstaller.exe" goto missing
if /i "%~1"=="--check" (
    echo Package found: "%CV_PACKAGE%"
    echo Command: VantageInstaller.exe Install -Vantage
    echo Check only. Installation was not started.
    exit /b 0
)

:verify_admin
powershell.exe -NoLogo -NoProfile -Command "$p=New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent()); if($p.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)){exit 0}else{exit 1}"
if not errorlevel 1 goto install
if /i "%~1"=="--elevated" goto admin_failed
echo Requesting administrator permission. Please accept the Windows UAC prompt.
powershell.exe -NoLogo -NoProfile -Command "try { $q=[char]34; $a='/d /s /c '+$q+$q+$env:CV_SCRIPT+$q+' --elevated '+$q+$env:CV_PACKAGE+$q+$q; $p=Start-Process -FilePath $env:ComSpec -ArgumentList $a -Verb RunAs -Wait -PassThru -ErrorAction Stop; exit $p.ExitCode } catch { Write-Host ('Could not start the administrator process: '+$_.Exception.Message); exit 1223 }"
set "CV_RESULT=%ERRORLEVEL%"
if "%CV_RESULT%"=="1223" pause
exit /b %CV_RESULT%

:install
if not exist "%CV_PACKAGE%\VantageInstaller.exe" goto missing
pushd "%CV_PACKAGE%"
if errorlevel 1 goto folder_failed
echo Installing Commercial Vantage, Vantage Service and Add-ins...
echo Package: "%CV_PACKAGE%"
echo.
VantageInstaller.exe Install -Vantage
set "CV_RESULT=%ERRORLEVEL%"
popd
echo.
if "%CV_RESULT%"=="0" goto success
if "%CV_RESULT%"=="3010" goto reboot
if "%CV_RESULT%"=="1641" goto reboot
echo Installer returned exit code %CV_RESULT%. Review the installer output above.
pause
exit /b %CV_RESULT%

:success
echo Installation completed successfully.
pause
exit /b 0

:reboot
echo Installation completed. A Windows restart is required. Exit code: %CV_RESULT%
pause
exit /b %CV_RESULT%

:missing
echo ERROR: VantageInstaller.exe was not found in:
echo "%CV_PACKAGE%"
echo Extract the complete Lenovo package into this folder, then run this file again.
if /i "%~1"=="--check" exit /b 2
pause
exit /b 2

:admin_failed
echo ERROR: Administrator permission was not granted.
pause
exit /b 5

:folder_failed
echo ERROR: Could not open the installation folder.
pause
exit /b 3
