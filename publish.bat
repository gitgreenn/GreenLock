@echo off
setlocal
set PATH=%USERPROFILE%\.dotnet;%PATH%
set DOTNET_ROOT=%USERPROFILE%\.dotnet

echo =============================================================
echo    Building Green Lock Optimized Distribution Suite
echo =============================================================
python "%~dp0build_optimized_suite.py"
endlocal
