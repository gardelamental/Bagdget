@echo off
cd /d "%~dp0"
dotnet publish Atelier.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=None -p:DebugSymbols=false -o Application
if errorlevel 1 (pause & exit /b)
start "" explorer Application
