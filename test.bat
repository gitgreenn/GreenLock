@echo off
set "PATH=%USERPROFILE%\.dotnet;%PATH%"
set "DOTNET_ROOT=%USERPROFILE%\.dotnet"
dotnet test tests\GreenLock.Tests\GreenLock.Tests.csproj --verbosity normal
