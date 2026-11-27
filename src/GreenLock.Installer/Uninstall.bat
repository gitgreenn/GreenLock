@echo off
setlocal
set "INSTALL_DIR=%LOCALAPPDATA%\Programs\GreenLock"

echo =============================================================
echo    Uninstalling Green Lock Security Suite
echo =============================================================
echo.

:: 1. Remove Context Menus and Associations
reg delete "HKCU\Software\Classes\*\shell\GreenLock" /f >nul 2>&1
reg delete "HKCU\Software\Classes\*\ContextMenus\GreenLock" /f >nul 2>&1
reg delete "HKCU\Software\Classes\Directory\shell\GreenLock" /f >nul 2>&1
reg delete "HKCU\Software\Classes\Directory\ContextMenus\GreenLock" /f >nul 2>&1
reg delete "HKCU\Software\Classes\Directory\Background\shell\GreenLock" /f >nul 2>&1
reg delete "HKCU\Software\Classes\Directory\Background\ContextMenus\GreenLock" /f >nul 2>&1
reg delete "HKCU\Software\Classes\.glk" /f >nul 2>&1
reg delete "HKCU\Software\Classes\GreenLock.EncryptedFile" /f >nul 2>&1
reg delete "HKCU\Software\Classes\.glkfolder" /f >nul 2>&1
reg delete "HKCU\Software\Classes\GreenLock.EncryptedFolder" /f >nul 2>&1
reg delete "HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall\GreenLock" /f >nul 2>&1

:: 2. Remove Shortcuts
del "%USERPROFILE%\Desktop\Green Lock.lnk" >nul 2>&1
del "%APPDATA%\Microsoft\Windows\Start Menu\Programs\Green Lock.lnk" >nul 2>&1

:: 3. Remove from User PATH
powershell -NoProfile -ExecutionPolicy Bypass -Command "$key=[Microsoft.Win32.Registry]::CurrentUser.OpenSubKey('Environment',$true); if($key){$p=$key.GetValue('Path','',[Microsoft.Win32.RegistryValueOptions]::DoNotExpandEnvironmentNames); $paths=$p -split ';' | Where-Object {$_ -and $_ -ne $env:INSTALL_DIR}; $key.SetValue('Path',($paths -join ';'),[Microsoft.Win32.RegistryValueKind]::ExpandString)}" >nul 2>&1

:: 4. Clean PowerShell Profile
powershell -NoProfile -ExecutionPolicy Bypass -Command "$p=$PROFILE; if (Test-Path $p) { $lines = Get-Content $p | Where-Object { $_ -notmatch 'Green Lock' -and $_ -notmatch 'Set-Alias -Name gl' -and $_ -notmatch 'Set-Alias -Name glk' }; Set-Content -Path $p -Value $lines }" >nul 2>&1

echo.
echo =============================================================
echo    Green Lock has been completely uninstalled.
echo =============================================================
echo.
pause
(goto) 2>nul & rmdir /s /q "%INSTALL_DIR%"
