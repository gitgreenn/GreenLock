@echo off
setlocal
echo Removing Green Lock Windows Explorer Context Menu from HKCU...

reg delete "HKCU\Software\Classes\*\shell\GreenLock" /f >nul 2>&1
reg delete "HKCU\Software\Classes\Directory\shell\GreenLock" /f >nul 2>&1
reg delete "HKCU\Software\Classes\.glk" /f >nul 2>&1
reg delete "HKCU\Software\Classes\GreenLock.EncryptedFile" /f >nul 2>&1
reg delete "HKCU\Software\Classes\.glkfolder" /f >nul 2>&1
reg delete "HKCU\Software\Classes\GreenLock.EncryptedFolder" /f >nul 2>&1

:: Remove CLI from User PATH
set "CLI_DIR=%~dp0publish\cli"
powershell -NoProfile -Command "
$key = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey('Environment', $true)
if ($key) {
    $p = $key.GetValue('Path', '', [Microsoft.Win32.RegistryValueOptions]::DoNotExpandEnvironmentNames)
    $paths = $p -split ';' | Where-Object { $_ -and $_ -notlike '*\Greenlock\GL\publish\cli*' }
    $key.SetValue('Path', ($paths -join ';'), [Microsoft.Win32.RegistryValueKind]::ExpandString)
}
" >nul 2>&1

echo.
echo =============================================================
echo  Green Lock Context Menu and Global CLI ('gl') Removed.
echo =============================================================
endlocal
