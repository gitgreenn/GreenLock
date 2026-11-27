@echo off
setlocal
set "EXE_PATH=%~dp0publish\app\GreenLock.UI.exe"

if not exist "%EXE_PATH%" (
    echo Building and publishing Green Lock executable first...
    call "%~dp0publish.bat"
)

if not exist "%EXE_PATH%" (
    echo Error: Could not find "%EXE_PATH%". Please run publish.bat first.
    pause
    exit /b 1
)

echo Registering Green Lock Windows Explorer Context Menu in HKCU...

:: 1. Files: "Green Lock" -> [Encrypt with Green Lock, Decrypt with Green Lock]
reg delete "HKCU\Software\Classes\*\shell\GreenLock" /f >nul 2>nul
reg delete "HKCU\Software\Classes\*\ContextMenus\GreenLock" /f >nul 2>nul

reg add "HKCU\Software\Classes\*\shell\GreenLock" /ve /d "Green Lock" /f >nul
reg add "HKCU\Software\Classes\*\shell\GreenLock" /v "MUIVerb" /d "Green Lock" /f >nul
reg add "HKCU\Software\Classes\*\shell\GreenLock" /v "Icon" /d "\"%EXE_PATH%\"" /f >nul
reg add "HKCU\Software\Classes\*\shell\GreenLock" /v "ExtendedSubCommandsKey" /d "*\ContextMenus\GreenLock" /f >nul

reg add "HKCU\Software\Classes\*\ContextMenus\GreenLock\shell\01_Encrypt" /ve /d "Encrypt with Green Lock" /f >nul
reg add "HKCU\Software\Classes\*\ContextMenus\GreenLock\shell\01_Encrypt" /v "MUIVerb" /d "Encrypt with Green Lock" /f >nul
reg add "HKCU\Software\Classes\*\ContextMenus\GreenLock\shell\01_Encrypt" /v "Icon" /d "\"%EXE_PATH%\"" /f >nul
reg add "HKCU\Software\Classes\*\ContextMenus\GreenLock\shell\01_Encrypt\command" /ve /d "\"%EXE_PATH%\" --encrypt \"%%1\"" /f >nul

reg add "HKCU\Software\Classes\*\ContextMenus\GreenLock\shell\02_Decrypt" /ve /d "Decrypt with Green Lock" /f >nul
reg add "HKCU\Software\Classes\*\ContextMenus\GreenLock\shell\02_Decrypt" /v "MUIVerb" /d "Decrypt with Green Lock" /f >nul
reg add "HKCU\Software\Classes\*\ContextMenus\GreenLock\shell\02_Decrypt" /v "Icon" /d "\"%EXE_PATH%\"" /f >nul
reg add "HKCU\Software\Classes\*\ContextMenus\GreenLock\shell\02_Decrypt\command" /ve /d "\"%EXE_PATH%\" --decrypt \"%%1\"" /f >nul

:: 2. Folders: "Green Lock" -> [Encrypt with Green Lock, Decrypt with Green Lock]
reg delete "HKCU\Software\Classes\Directory\shell\GreenLock" /f >nul 2>nul
reg delete "HKCU\Software\Classes\Directory\ContextMenus\GreenLock" /f >nul 2>nul

reg add "HKCU\Software\Classes\Directory\shell\GreenLock" /ve /d "Green Lock" /f >nul
reg add "HKCU\Software\Classes\Directory\shell\GreenLock" /v "MUIVerb" /d "Green Lock" /f >nul
reg add "HKCU\Software\Classes\Directory\shell\GreenLock" /v "Icon" /d "\"%EXE_PATH%\"" /f >nul
reg add "HKCU\Software\Classes\Directory\shell\GreenLock" /v "ExtendedSubCommandsKey" /d "Directory\ContextMenus\GreenLock" /f >nul

reg add "HKCU\Software\Classes\Directory\ContextMenus\GreenLock\shell\01_Encrypt" /ve /d "Encrypt with Green Lock" /f >nul
reg add "HKCU\Software\Classes\Directory\ContextMenus\GreenLock\shell\01_Encrypt" /v "MUIVerb" /d "Encrypt with Green Lock" /f >nul
reg add "HKCU\Software\Classes\Directory\ContextMenus\GreenLock\shell\01_Encrypt" /v "Icon" /d "\"%EXE_PATH%\"" /f >nul
reg add "HKCU\Software\Classes\Directory\ContextMenus\GreenLock\shell\01_Encrypt\command" /ve /d "\"%EXE_PATH%\" --encrypt \"%%1\"" /f >nul

reg add "HKCU\Software\Classes\Directory\ContextMenus\GreenLock\shell\02_Decrypt" /ve /d "Decrypt with Green Lock" /f >nul
reg add "HKCU\Software\Classes\Directory\ContextMenus\GreenLock\shell\02_Decrypt" /v "MUIVerb" /d "Decrypt with Green Lock" /f >nul
reg add "HKCU\Software\Classes\Directory\ContextMenus\GreenLock\shell\02_Decrypt" /v "Icon" /d "\"%EXE_PATH%\"" /f >nul
reg add "HKCU\Software\Classes\Directory\ContextMenus\GreenLock\shell\02_Decrypt\command" /ve /d "\"%EXE_PATH%\" --decrypt \"%%1\"" /f >nul

:: 3. Folder Background: "Green Lock" -> [Encrypt with Green Lock, Decrypt with Green Lock]
reg delete "HKCU\Software\Classes\Directory\Background\shell\GreenLock" /f >nul 2>nul
reg delete "HKCU\Software\Classes\Directory\Background\ContextMenus\GreenLock" /f >nul 2>nul

reg add "HKCU\Software\Classes\Directory\Background\shell\GreenLock" /ve /d "Green Lock" /f >nul
reg add "HKCU\Software\Classes\Directory\Background\shell\GreenLock" /v "MUIVerb" /d "Green Lock" /f >nul
reg add "HKCU\Software\Classes\Directory\Background\shell\GreenLock" /v "Icon" /d "\"%EXE_PATH%\"" /f >nul
reg add "HKCU\Software\Classes\Directory\Background\shell\GreenLock" /v "ExtendedSubCommandsKey" /d "Directory\Background\ContextMenus\GreenLock" /f >nul

reg add "HKCU\Software\Classes\Directory\Background\ContextMenus\GreenLock\shell\01_Encrypt" /ve /d "Encrypt with Green Lock" /f >nul
reg add "HKCU\Software\Classes\Directory\Background\ContextMenus\GreenLock\shell\01_Encrypt" /v "MUIVerb" /d "Encrypt with Green Lock" /f >nul
reg add "HKCU\Software\Classes\Directory\Background\ContextMenus\GreenLock\shell\01_Encrypt" /v "Icon" /d "\"%EXE_PATH%\"" /f >nul
reg add "HKCU\Software\Classes\Directory\Background\ContextMenus\GreenLock\shell\01_Encrypt\command" /ve /d "\"%EXE_PATH%\" --encrypt \"%%V\"" /f >nul

reg add "HKCU\Software\Classes\Directory\Background\ContextMenus\GreenLock\shell\02_Decrypt" /ve /d "Decrypt with Green Lock" /f >nul
reg add "HKCU\Software\Classes\Directory\Background\ContextMenus\GreenLock\shell\02_Decrypt" /v "MUIVerb" /d "Decrypt with Green Lock" /f >nul
reg add "HKCU\Software\Classes\Directory\Background\ContextMenus\GreenLock\shell\02_Decrypt" /v "Icon" /d "\"%EXE_PATH%\"" /f >nul
reg add "HKCU\Software\Classes\Directory\Background\ContextMenus\GreenLock\shell\02_Decrypt\command" /ve /d "\"%EXE_PATH%\" --decrypt \"%%V\"" /f >nul

:: 4. Windows 11 default right-click menu: enable classic context menu so Green Lock shows directly in default popup
reg add "HKCU\Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\InprocServer32" /f /ve >nul 2>nul

:: 5. .glk Files association (double click opens directly in Green Lock)
reg add "HKCU\Software\Classes\.glk" /ve /d "GreenLock.EncryptedFile" /f >nul
reg add "HKCU\Software\Classes\GreenLock.EncryptedFile" /ve /d "Green Lock Encrypted File" /f >nul
reg add "HKCU\Software\Classes\GreenLock.EncryptedFile\DefaultIcon" /ve /d "\"%EXE_PATH%\",0" /f >nul
reg add "HKCU\Software\Classes\GreenLock.EncryptedFile\shell\open\command" /ve /d "\"%EXE_PATH%\" \"%%1\"" /f >nul

:: 6. .glkfolder Vaults association
reg add "HKCU\Software\Classes\.glkfolder" /ve /d "GreenLock.EncryptedFolder" /f >nul
reg add "HKCU\Software\Classes\GreenLock.EncryptedFolder" /ve /d "Green Lock Encrypted Folder Vault" /f >nul
reg add "HKCU\Software\Classes\GreenLock.EncryptedFolder\DefaultIcon" /ve /d "\"%EXE_PATH%\",0" /f >nul
reg add "HKCU\Software\Classes\GreenLock.EncryptedFolder\shell\open\command" /ve /d "\"%EXE_PATH%\" \"%%1\"" /f >nul

:: Clean up legacy CLSID
set "CLSID={87654321-GL01-4960-9876-000000000001}"
reg delete "HKCU\Software\Classes\CLSID\%CLSID%" /f >nul 2>nul

:: Restart Windows Explorer so changes take effect immediately in default popup
taskkill /f /im explorer.exe >nul 2>nul
start explorer.exe

:: 4. .glk Files association (double click opens directly in Green Lock)
reg add "HKCU\Software\Classes\.glk" /ve /d "GreenLock.EncryptedFile" /f >nul
reg add "HKCU\Software\Classes\GreenLock.EncryptedFile" /ve /d "Green Lock Encrypted File" /f >nul
reg add "HKCU\Software\Classes\GreenLock.EncryptedFile\DefaultIcon" /ve /d "\"%EXE_PATH%\",0" /f >nul
reg add "HKCU\Software\Classes\GreenLock.EncryptedFile\shell\open\command" /ve /d "\"%EXE_PATH%\" \"%%1\"" /f >nul

:: 5. .glkfolder Vaults association
reg add "HKCU\Software\Classes\.glkfolder" /ve /d "GreenLock.EncryptedFolder" /f >nul
reg add "HKCU\Software\Classes\GreenLock.EncryptedFolder" /ve /d "Green Lock Encrypted Folder Vault" /f >nul
reg add "HKCU\Software\Classes\GreenLock.EncryptedFolder\DefaultIcon" /ve /d "\"%EXE_PATH%\",0" /f >nul
reg add "HKCU\Software\Classes\GreenLock.EncryptedFolder\shell\open\command" /ve /d "\"%EXE_PATH%\" \"%%1\"" /f >nul

:: Clean up legacy CLSID
set "CLSID={87654321-GL01-4960-9876-000000000001}"
reg delete "HKCU\Software\Classes\CLSID\%CLSID%" /f >nul 2>nul

:: 6. Add CLI directory to User PATH so 'gl' command works globally in every terminal
set "CLI_DIR=%~dp0publish\cli"
if exist "%CLI_DIR%" (
    echo Adding "%CLI_DIR%" to User PATH for global terminal access...
    for /f "tokens=2* delims= " %%A in ('reg query "HKCU\Environment" /v Path 2^>nul') do set "USER_PATH=%%B"
    echo "%USER_PATH%" | find /i "%CLI_DIR%" >nul
    if errorlevel 1 (
        if defined USER_PATH (
            reg add "HKCU\Environment" /v Path /t REG_EXPAND_SZ /d "%USER_PATH%;%CLI_DIR%" /f >nul
        ) else (
            reg add "HKCU\Environment" /v Path /t REG_EXPAND_SZ /d "%CLI_DIR%" /f >nul
        )
    )
)

:: 7. Configure PowerShell profile so bare 'gl' overrides PowerShell's built-in 'Get-Location' alias
powershell -NoProfile -Command "$prof=$PROFILE; if ($prof) { $dir=Split-Path $prof; if (!(Test-Path $dir)){New-Item -ItemType Directory -Path $dir -Force|Out-Null}; $cmd='if (Test-Path Alias:gl){Remove-Item Alias:gl -Force -ErrorAction SilentlyContinue}; Set-Alias -Name gl -Value \"%CLI_DIR%\gl.exe\" -Option AllScope -Force -ErrorAction SilentlyContinue'; if(Test-Path $prof){$t=Get-Content $prof -Raw; if($t -notmatch 'Set-Alias -Name gl'){Add-Content -Path $prof -Value ('`n# Green Lock CLI Alias`n'+$cmd)}} else {Set-Content -Path $prof -Value ('# Green Lock CLI Alias`n'+$cmd)} }" >nul 2>&1

echo.
echo =============================================================
echo  Green Lock Windows Explorer Integration ^& Global 'gl' CLI Registered!
echo.
echo  - Terminal: Type 'gl -h' or 'gl.exe -h' in any terminal
echo  - Right-click any file: "Green Lock" -^> "Encrypt" / "Decrypt"
echo  - Right-click any folder: "Green Lock" -^> "Encrypt" / "Decrypt"
echo  - Double-click any .glk file to decrypt ^& open
echo =============================================================
endlocal
