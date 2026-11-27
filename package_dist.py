import os
import shutil
import zipfile

src_app = r"c:\Users\SABUJ\Downloads\Greenlock\GL\publish\app\GreenLock.UI.exe"
src_cli = r"c:\Users\SABUJ\Downloads\Greenlock\GL\publish\cli"
src_portable = r"c:\Users\SABUJ\Downloads\Greenlock\GL\publish\portable\GreenLock.PortableDecryptor.exe"
src_icons = r"c:\Users\SABUJ\Downloads\Greenlock\GL"
dist_dir = r"c:\Users\SABUJ\Downloads\gl"

os.makedirs(dist_dir, exist_ok=True)

# Copy executables
shutil.copy2(src_app, os.path.join(dist_dir, "GreenLock.exe"))
shutil.copy2(os.path.join(src_cli, "gl.exe"), os.path.join(dist_dir, "gl.exe"))
shutil.copy2(os.path.join(src_cli, "gl.cmd"), os.path.join(dist_dir, "gl.cmd"))
shutil.copy2(os.path.join(src_cli, "glk.exe"), os.path.join(dist_dir, "glk.exe"))
shutil.copy2(os.path.join(src_cli, "glk.cmd"), os.path.join(dist_dir, "glk.cmd"))
shutil.copy2(src_portable, os.path.join(dist_dir, "GreenLock.PortableDecryptor.exe"))

# Copy icons
shutil.copy2(os.path.join(src_icons, "app.ico"), os.path.join(dist_dir, "app.ico"))
shutil.copy2(os.path.join(src_icons, "file.ico"), os.path.join(dist_dir, "file.ico"))

print(f"Copied files to {dist_dir}:")
for f in os.listdir(dist_dir):
    p = os.path.join(dist_dir, f)
    print(f"  {f:32} {os.path.getsize(p):10,d} bytes")

# Create zip
zip_path = r"c:\Users\SABUJ\Downloads\gl.zip"
with zipfile.ZipFile(zip_path, 'w', zipfile.ZIP_DEFLATED) as z:
    for root, dirs, files in os.walk(dist_dir):
        for f in files:
            full_path = os.path.join(root, f)
            arcname = os.path.relpath(full_path, dist_dir)
            z.write(full_path, arcname)

print(f"\nCreated zip: {zip_path} ({os.path.getsize(zip_path):,d} bytes)")
