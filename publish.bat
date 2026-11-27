@echo off
setlocal
set PATH=%USERPROFILE%\.dotnet;%PATH%
set DOTNET_ROOT=%USERPROFILE%\.dotnet

echo =============================================================
echo    Building Green Lock Distribution Suite (win-x64)
echo =============================================================

echo.
echo [1/3] Publishing Standalone Portable Decryptor...
dotnet publish "%~dp0src\GreenLock.PortableDecryptor\GreenLock.PortableDecryptor.csproj" -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o "%~dp0publish\portable"
if %ERRORLEVEL% neq 0 (
    echo Portable Decryptor publish failed with error code %ERRORLEVEL%.
    exit /b %ERRORLEVEL%
)

echo.
echo [2/3] Publishing Standalone Command-Line Interface (CLI)...
dotnet publish "%~dp0src\GreenLock.Cli\GreenLock.Cli.csproj" -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o "%~dp0publish\cli"
if %ERRORLEVEL% neq 0 (
    echo CLI publish failed with error code %ERRORLEVEL%.
    exit /b %ERRORLEVEL%
)
copy /y "%~dp0publish\cli\GreenLock.Cli.exe" "%~dp0publish\cli\gl.exe" >nul
copy /y "%~dp0publish\cli\GreenLock.Cli.exe" "%~dp0publish\cli\glk.exe" >nul
copy /y "%~dp0publish\cli\GreenLock.Cli.exe" "%~dp0publish\cli\greenlock.exe" >nul
echo @echo off > "%~dp0publish\cli\gl.cmd"
echo "%%~dp0gl.exe" %%* >> "%~dp0publish\cli\gl.cmd"
echo @echo off > "%~dp0publish\cli\glk.cmd"
echo "%%~dp0glk.exe" %%* >> "%~dp0publish\cli\glk.cmd"
echo @echo off > "%~dp0publish\cli\greenlock.cmd"
echo "%%~dp0greenlock.exe" %%* >> "%~dp0publish\cli\greenlock.cmd"

echo.
echo [3/3] Publishing Desktop Application (WPF GUI)...
dotnet publish "%~dp0src\GreenLock.UI\GreenLock.UI.csproj" -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o "%~dp0publish\app"
if %ERRORLEVEL% neq 0 (
    echo Desktop App publish failed with error code %ERRORLEVEL%.
    exit /b %ERRORLEVEL%
)

echo.
echo =============================================================
echo    Green Lock Distribution Package Complete!
echo    - Desktop GUI:         %~dp0publish\app\GreenLock.UI.exe
echo    - Standalone CLI:      %~dp0publish\cli\GreenLock.Cli.exe
echo    - Portable Decryptor:  %~dp0publish\portable\GreenLock.PortableDecryptor.exe
echo =============================================================
endlocal
