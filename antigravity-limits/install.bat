@echo off
setlocal
title Antigravity Limits - Rainmeter Skin Installer
cd /d "%~dp0"

echo ===============================================================================
echo          Google Antigravity Limits HUD - Rainmeter Skin Installer
echo ===============================================================================
echo.

:: -----------------------------------------------------------------------------
:: Step 1: Detect Rainmeter Skins Directory
:: -----------------------------------------------------------------------------
echo [*] Detecting Rainmeter skins directory...
set "SKIN_PATH="

:: Check Rainmeter.ini in %APPDATA%\Rainmeter\Rainmeter.ini (type decodes UTF-16 LE BOM)
if exist "%APPDATA%\Rainmeter\Rainmeter.ini" (
    for /f "usebackq tokens=1,* delims==" %%A in (`type "%APPDATA%\Rainmeter\Rainmeter.ini"`) do (
        if /i "%%A"=="SkinPath" if not defined SKIN_PATH set "SKIN_PATH=%%B"
    )
)

:: Fallback 1: Registry query
if not defined SKIN_PATH (
    for /f "tokens=2,*" %%A in ('reg query "HKCU\Software\Rainmeter" /v "SkinPath" 2^>nul ^| findstr /i "SkinPath"') do (
        set "SKIN_PATH=%%B"
    )
)

:: Fallback 2: OneDrive Documents
if not defined SKIN_PATH (
    if defined OneDrive (
        if exist "%OneDrive%\Documents\Rainmeter\Skins" set "SKIN_PATH=%OneDrive%\Documents\Rainmeter\Skins\"
    )
)

:: Fallback 3: UserProfile Documents
if not defined SKIN_PATH (
    if exist "%USERPROFILE%\Documents\Rainmeter\Skins" (
        set "SKIN_PATH=%USERPROFILE%\Documents\Rainmeter\Skins\"
    )
)

:: Fallback 4: Windows Known Folder (Personal / Documents)
if not defined SKIN_PATH (
    for /f "tokens=2,*" %%A in ('reg query "HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders" /v "Personal" 2^>nul ^| findstr /i "Personal"') do (
        call set "DOCS_DIR=%%B"
    )
    if defined DOCS_DIR (
        if exist "%DOCS_DIR%\Rainmeter\Skins" set "SKIN_PATH=%DOCS_DIR%\Rainmeter\Skins\"
    )
)

if not defined SKIN_PATH (
    echo [!] Could not automatically locate your Rainmeter Skins folder.
    echo     Please make sure Rainmeter is installed.
    echo.
    set /p "SKIN_PATH=Enter the full path to your Rainmeter Skins folder: "
)

if not defined SKIN_PATH (
    echo [ERROR] No destination path provided. Installation cancelled.
    pause
    exit /b 1
)

:: Strip surrounding quotes if user entered them via drag-and-drop
set "SKIN_PATH=%SKIN_PATH:"=%"

:: Remove trailing slash if present
if "%SKIN_PATH:~-1%"=="\" set "SKIN_PATH=%SKIN_PATH:~0,-1%"

if not exist "%SKIN_PATH%" (
    echo [ERROR] Specified skins directory does not exist:
    echo         "%SKIN_PATH%"
    pause
    exit /b 1
)

echo [+] Rainmeter Skins directory found:
echo     "%SKIN_PATH%"
echo.

:: -----------------------------------------------------------------------------
:: Step 2: Ensure AntigravityBridge.exe Binary Exists (Build from src if missing)
:: -----------------------------------------------------------------------------
set "TARGET_DIR=%SKIN_PATH%\AntigravityQuota"
set "HUD_DIR=%TARGET_DIR%\QuotaHUD"
set "RES_DIR=%TARGET_DIR%\@Resources"

if not exist "skin\@Resources\AntigravityBridge.exe" (
    echo [*] AntigravityBridge.exe not found in prebuilt folder. Compiling from source...
    call "%~dp0src\build.bat"
    if not exist "skin\@Resources\AntigravityBridge.exe" (
        echo [ERROR] Compilation failed. Please check your .NET Framework installation.
        pause
        exit /b 1
    )
    echo [+] Compilation complete.
)

:: -----------------------------------------------------------------------------
:: Step 3: Deploy Files to Rainmeter Skins Directory
:: -----------------------------------------------------------------------------
echo [*] Deploying AntigravityQuota skin...
if not exist "%HUD_DIR%" mkdir "%HUD_DIR%"
if not exist "%RES_DIR%" mkdir "%RES_DIR%"

copy /y "skin\QuotaHUD\QuotaHUD.ini" "%HUD_DIR%\" >nul
copy /y "skin\@Resources\HUDLayout.lua" "%RES_DIR%\" >nul
copy /y "skin\@Resources\AccountsMeters.inc" "%RES_DIR%\" >nul
copy /y "skin\@Resources\AntigravityBridge.exe" "%RES_DIR%\" >nul

:: Create initial LiveQuota.inc and UserState.inc from static UTF-16 LE templates if missing
if not exist "%RES_DIR%\LiveQuota.inc" copy /y "skin\@Resources\LiveQuota.default.inc" "%RES_DIR%\LiveQuota.inc" >nul
if not exist "%RES_DIR%\UserState.inc" copy /y "skin\@Resources\UserState.default.inc" "%RES_DIR%\UserState.inc" >nul

:: If a shared Antigravity vault already exists (e.g. from AgVerse/TrafficMonitor), populate LiveQuota.inc immediately
if exist "%LOCALAPPDATA%\AntigravityQuota\vault.dat" (
    echo [*] Existing Antigravity vault detected. Syncing accounts to HUD...
    "%RES_DIR%\AntigravityBridge.exe" sync
)

echo [+] Files deployed successfully to:
echo     "%TARGET_DIR%"
echo.

:: -----------------------------------------------------------------------------
:: Step 4: Refresh Rainmeter & Activate Skin
:: -----------------------------------------------------------------------------
set "RM_EXE=%ProgramFiles%\Rainmeter\Rainmeter.exe"
if not exist "%RM_EXE%" set "RM_EXE=%ProgramFiles(x86)%\Rainmeter\Rainmeter.exe"

if exist "%RM_EXE%" (
    echo [*] Refreshing Rainmeter and activating AntigravityQuota HUD...
    "%RM_EXE%" !RefreshApp
    timeout /t 1 /nobreak >nul
    "%RM_EXE%" !ActivateConfig "AntigravityQuota\QuotaHUD" "QuotaHUD.ini"
    timeout /t 1 /nobreak >nul
    "%RM_EXE%" !Refresh "AntigravityQuota\QuotaHUD"
    echo [+] Skin activated!
) else (
    echo [!] Rainmeter executable not found at default location.
    echo     Please open Rainmeter manually and load "AntigravityQuota\QuotaHUD\QuotaHUD.ini".
)

echo.
echo ===============================================================================
echo                           INSTALLATION COMPLETE!
echo ===============================================================================
echo.
echo Would you like to open the Account Manager now to link your Google account?
set /p "LAUNCH_MGR=[Y/N] (Default is Y): "
if /i "%LAUNCH_MGR%"=="N" goto finish

start "" "%RES_DIR%\AntigravityBridge.exe" manage obsidian

:finish
echo.
echo Enjoy your new Antigravity Limits HUD!
pause
