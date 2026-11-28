import os
import sys
import shutil
import subprocess
import zipfile

PROJECT_DIR = r"C:\Users\SABUJ\Desktop\Projects\GreenLock"
DOTNET = os.path.expandvars(r"%USERPROFILE%\.dotnet\dotnet.exe")
CERT_THUMBPRINT = "4E03C102D835AC607B9EB8BAB48B2C8898D3393C"
OUTPUT_DESKTOP_DIR = r"C:\Users\SABUJ\Desktop\GreenLock-Optimized"

env = os.environ.copy()
dotnet_dir = os.path.expandvars(r"%USERPROFILE%\.dotnet")
env["PATH"] = dotnet_dir + ";" + env.get("PATH", "")
env["DOTNET_ROOT"] = dotnet_dir

def run_cmd(cmd, cwd=PROJECT_DIR):
    print(f"--> Running: {cmd}")
    res = subprocess.run(cmd, shell=True, cwd=cwd, env=env, capture_output=True, text=True)
    if res.returncode != 0:
        print(f"STDOUT:\n{res.stdout}")
        print(f"STDERR:\n{res.stderr}")
        raise RuntimeError(f"Command failed with code {res.returncode}: {cmd}")
    print(res.stdout[-300:] if len(res.stdout) > 300 else res.stdout)
    return res.stdout

def sign_file(file_path):
    print(f"  Signing {os.path.basename(file_path)} with CN=gitgreen...")
    ps_cmd = f"$cert = Get-ChildItem Cert:\\CurrentUser\\My\\{CERT_THUMBPRINT}; Set-AuthenticodeSignature -FilePath '{file_path}' -Certificate $cert -TimestampServer 'http://timestamp.digicert.com' -HashAlgorithm SHA256"
    res = subprocess.run(["powershell", "-NoProfile", "-ExecutionPolicy", "Bypass", "-Command", ps_cmd], capture_output=True, text=True)
    if res.returncode != 0 or "UnknownError" in res.stdout or "Error" in res.stderr:
        # Fallback without timestamp if network/timestamp fails
        print("    Timestamping notice, falling back to local SHA256 signature...")
        ps_cmd_notimestamp = f"$cert = Get-ChildItem Cert:\\CurrentUser\\My\\{CERT_THUMBPRINT}; Set-AuthenticodeSignature -FilePath '{file_path}' -Certificate $cert -HashAlgorithm SHA256"
        res2 = subprocess.run(["powershell", "-NoProfile", "-ExecutionPolicy", "Bypass", "-Command", ps_cmd_notimestamp], capture_output=True, text=True)
        print(res2.stdout)
    else:
        print(res.stdout)

def main():
    print("=============================================================")
    print("   Building Green Lock Optimized Suite (Option A)")
    print("=============================================================")

    shared_dir = os.path.join(PROJECT_DIR, "publish", "shared_payload")
    cli_dir = os.path.join(PROJECT_DIR, "publish", "cli_temp")
    port_dir = os.path.join(PROJECT_DIR, "publish", "port_temp")
    inst_dir = os.path.join(PROJECT_DIR, "publish", "installer_out")

    for d in [shared_dir, cli_dir, port_dir, inst_dir]:
        if os.path.exists(d):
            shutil.rmtree(d, ignore_errors=True)
        os.makedirs(d, exist_ok=True)

    # 1. Publish GreenLock.UI self-contained folder
    print("\n[1/6] Publishing Desktop UI (WPF) with single shared runtime...")
    run_cmd(f'"{DOTNET}" publish src\\GreenLock.UI\\GreenLock.UI.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -o "{shared_dir}"')

    # Rename GreenLock.UI.exe to GreenLock.exe, and keep GreenLock.UI.exe
    src_ui_exe = os.path.join(shared_dir, "GreenLock.UI.exe")
    dest_ui_exe = os.path.join(shared_dir, "GreenLock.exe")
    if os.path.exists(src_ui_exe):
        shutil.copy2(src_ui_exe, dest_ui_exe)

    # 2. Publish GreenLock.Cli self-contained folder
    print("\n[2/6] Publishing CLI Suite...")
    run_cmd(f'"{DOTNET}" publish src\\GreenLock.Cli\\GreenLock.Cli.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -o "{cli_dir}"')
    
    # Copy CLI files to shared payload
    cli_files = [
        "GreenLock.Cli.exe", "GreenLock.Cli.dll", "GreenLock.Cli.runtimeconfig.json", "GreenLock.Cli.deps.json"
    ]
    for cf in cli_files:
        src = os.path.join(cli_dir, cf)
        if os.path.exists(src):
            shutil.copy2(src, os.path.join(shared_dir, cf))

    # Copy gl.exe and glk.exe
    shutil.copy2(os.path.join(cli_dir, "GreenLock.Cli.exe"), os.path.join(shared_dir, "gl.exe"))
    shutil.copy2(os.path.join(cli_dir, "GreenLock.Cli.exe"), os.path.join(shared_dir, "glk.exe"))
    shutil.copy2(os.path.join(cli_dir, "GreenLock.Cli.exe"), os.path.join(shared_dir, "greenlock.exe"))

    # Create command script wrappers
    with open(os.path.join(shared_dir, "gl.cmd"), "w", encoding="utf-8") as f:
        f.write('@echo off\n"%~dp0gl.exe" %*\n')
    with open(os.path.join(shared_dir, "glk.cmd"), "w", encoding="utf-8") as f:
        f.write('@echo off\n"%~dp0glk.exe" %*\n')
    with open(os.path.join(shared_dir, "greenlock.cmd"), "w", encoding="utf-8") as f:
        f.write('@echo off\n"%~dp0greenlock.exe" %*\n')

    # 3. Publish GreenLock.PortableDecryptor
    print("\n[3/6] Publishing Portable Decryptor...")
    run_cmd(f'"{DOTNET}" publish src\\GreenLock.PortableDecryptor\\GreenLock.PortableDecryptor.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -o "{port_dir}"')
    port_files = [
        "GreenLock.PortableDecryptor.exe", "GreenLock.PortableDecryptor.dll",
        "GreenLock.PortableDecryptor.runtimeconfig.json", "GreenLock.PortableDecryptor.deps.json"
    ]
    for pf in port_files:
        src = os.path.join(port_dir, pf)
        if os.path.exists(src):
            shutil.copy2(src, os.path.join(shared_dir, pf))

    # 4. Copy icons, uninstall script, readme
    shutil.copy2(os.path.join(PROJECT_DIR, "app.ico"), os.path.join(shared_dir, "app.ico"))
    shutil.copy2(os.path.join(PROJECT_DIR, "file.ico"), os.path.join(shared_dir, "file.ico"))
    
    uninstall_bat = r'''@echo off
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
    with open(os.path.join(shared_dir, "Uninstall.bat"), "w", encoding="utf-8") as f:
        f.write(uninstall_bat)

    readme_content = """Green Lock Security Suite v2.4.0
==============================================
Military-grade AES-256-GCM authenticated encryption for Windows files and folders.

Commands:
  gl encrypt <file|folder> [password]
  gl decrypt <file|folder> [password]
  gl -h

Documentation & Source:
https://github.com/gitgreenn/GreenLock
"""
    with open(os.path.join(shared_dir, "README.txt"), "w", encoding="utf-8") as f:
        f.write(readme_content)

    # Remove .pdb files and createdump.exe to save space
    for r, _, files in os.walk(shared_dir):
        for f in files:
            if f.endswith(".pdb") or f.lower() == "createdump.exe":
                os.remove(os.path.join(r, f))

    # Sign internal EXEs
    print("\n[4/6] Digitally signing all suite executables...")
    for exe_name in ["GreenLock.exe", "GreenLock.UI.exe", "gl.exe", "glk.exe", "greenlock.exe", "GreenLock.Cli.exe", "GreenLock.PortableDecryptor.exe"]:
        epath = os.path.join(shared_dir, exe_name)
        if os.path.exists(epath):
            sign_file(epath)

    # 5. Pack into payload.zip
    print("\n[5/6] Packing deduplicated payload.zip for installer...")
    payload_dest = os.path.join(PROJECT_DIR, "src", "GreenLock.Installer", "payload.zip")
    with zipfile.ZipFile(payload_dest, "w", zipfile.ZIP_DEFLATED, compresslevel=9) as z:
        for r, _, files in os.walk(shared_dir):
            for f in files:
                full = os.path.join(r, f)
                rel = os.path.relpath(full, shared_dir)
                z.write(full, rel)
    
    zip_size_mb = os.path.getsize(payload_dest) / (1024 * 1024)
    print(f"  payload.zip generated: {zip_size_mb:.2f} MB (Deduplicated)")

    # 6. Publish GreenLockSetup.exe
    print("\n[6/6] Publishing and signing GreenLockSetup.exe...")
    run_cmd(f'"{DOTNET}" publish src\\GreenLock.Installer\\GreenLock.Installer.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o "{inst_dir}"')

    installer_exe = os.path.join(inst_dir, "GreenLockSetup.exe")
    sign_file(installer_exe)

    inst_size_mb = os.path.getsize(installer_exe) / (1024 * 1024)
    print(f"\nFinal GreenLockSetup.exe size: {inst_size_mb:.2f} MB")

    # Save to requested new output folder
    os.makedirs(OUTPUT_DESKTOP_DIR, exist_ok=True)
    out_installer_exe = os.path.join(OUTPUT_DESKTOP_DIR, "GreenLockSetup.exe")
    shutil.copy2(installer_exe, out_installer_exe)

    out_zip = os.path.join(OUTPUT_DESKTOP_DIR, "GreenLockSetup.zip")
    with zipfile.ZipFile(out_zip, "w", zipfile.ZIP_DEFLATED, compresslevel=9) as z:
        z.write(out_installer_exe, "GreenLockSetup.exe")

    # Also copy to project root for repo compatibility
    shutil.copy2(installer_exe, os.path.join(PROJECT_DIR, "GreenLockSetup.exe"))
    shutil.copy2(out_zip, os.path.join(PROJECT_DIR, "GreenLockSetup.zip"))

    print("\n=============================================================")
    print(f"SUCCESS! Optimized deliverables saved to: {OUTPUT_DESKTOP_DIR}")
    print(f"  - GreenLockSetup.exe : {os.path.getsize(out_installer_exe) / (1024*1024):.2f} MB")
    print(f"  - GreenLockSetup.zip : {os.path.getsize(out_zip) / (1024*1024):.2f} MB")
    print("=============================================================")

if __name__ == "__main__":
    main()
