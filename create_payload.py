import os
import zipfile
import shutil

installer_dir = r"c:\Users\SABUJ\Downloads\Greenlock\GL\src\GreenLock.Installer"
os.makedirs(installer_dir, exist_ok=True)

zip_dest = os.path.join(installer_dir, "payload.zip")

uninstall_content = r'''@echo off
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
'''

uninstall_path = os.path.join(installer_dir, "Uninstall.bat")
with open(uninstall_path, "w", encoding="utf-8") as f:
    f.write(uninstall_content)

app_dir = r"c:\Users\SABUJ\Downloads\Greenlock\GL\publish\app"
cli_dir = r"c:\Users\SABUJ\Downloads\Greenlock\GL\publish\cli"
portable_dir = r"c:\Users\SABUJ\Downloads\Greenlock\GL\publish\portable"
root_dir = r"c:\Users\SABUJ\Downloads\Greenlock\GL"

files_to_pack = {}

# 1. Add all app files (including runtime DLLs)
for fname in os.listdir(app_dir):
    full = os.path.join(app_dir, fname)
    if os.path.isfile(full):
        arc = "GreenLock.exe" if fname.lower() == "greenlock.ui.exe" else fname
        files_to_pack[arc] = full

# 2. Add CLI files
for fname in ["gl.exe", "gl.cmd", "glk.exe", "glk.cmd"]:
    full = os.path.join(cli_dir, fname)
    if os.path.exists(full):
        files_to_pack[fname] = full

# 3. Add Portable Decryptor
portable_exe = os.path.join(portable_dir, "GreenLock.PortableDecryptor.exe")
if os.path.exists(portable_exe):
    files_to_pack["GreenLock.PortableDecryptor.exe"] = portable_exe

# 4. Add Icons & Documentation & Uninstaller
files_to_pack["app.ico"] = os.path.join(root_dir, "app.ico")
files_to_pack["file.ico"] = os.path.join(root_dir, "file.ico")
files_to_pack["README.txt"] = r"c:\Users\SABUJ\Downloads\gl\README.txt"
files_to_pack["Uninstall.bat"] = uninstall_path

print("Building payload.zip...")
with zipfile.ZipFile(zip_dest, "w", zipfile.ZIP_DEFLATED, compresslevel=6) as z:
    for arc, src in files_to_pack.items():
        if os.path.exists(src):
            print(f"  Adding {arc} ({os.path.getsize(src):,d} bytes)")
            z.write(src, arc)
        else:
            print(f"  WARNING: missing {src}")

print(f"Created payload.zip: {zip_dest} ({os.path.getsize(zip_dest):,d} bytes)")
