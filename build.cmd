@echo off
rem Windows build. Needs the .NET SDK (https://dotnet.microsoft.com/download) or Visual Studio 2019+.
rem The first build downloads the .NET Framework 4.8 reference assemblies from NuGet.
cd /d "%~dp0"
dotnet build LMLSage.csproj -c Release || exit /b 1
echo.
echo Built bin\Release\net48\LMLSage.exe
