@echo off
setlocal
cd /d "%~dp0"
where dotnet >nul 2>&1 || goto missing
set "PROJECT=src\CronoxWallpaperManager\CronoxWallpaperManager.csproj"
set "OUT=%~dp0dist\CronoxWallpaperManager"
dotnet publish "%PROJECT%" -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o "%OUT%"
if errorlevel 1 goto fail
if not exist "%OUT%\config.json" copy /y "%~dp0config.example.json" "%OUT%\config.json" >nul
if not exist "%OUT%\wallpapers" mkdir "%OUT%\wallpapers"
if not exist "%OUT%\cache" mkdir "%OUT%\cache"
if not exist "%OUT%\logs" mkdir "%OUT%\logs"
copy /y "%~dp0README.md" "%OUT%\README.md" >nul
copy /y "%~dp0README.zh-CN.md" "%OUT%\README.zh-CN.md" >nul
copy /y "%~dp0THIRD-PARTY-NOTICES.md" "%OUT%\THIRD-PARTY-NOTICES.md" >nul
copy /y "%~dp0LICENSE" "%OUT%\LICENSE" >nul
copy /y "%~dp0CHANGELOG.md" "%OUT%\CHANGELOG.md" >nul
if not exist "%OUT%\tools" mkdir "%OUT%\tools"
if exist "%~dp0assets" xcopy "%~dp0assets" "%OUT%\assets\" /E /I /Y >nul
echo.
echo Build completed: "%OUT%\CronoxWallpaperManager.exe"
explorer "%OUT%"
pause
exit /b 0
:missing
echo .NET 8 SDK is required to build the project.
echo Install it with: winget install --id Microsoft.DotNet.SDK.8 --exact
pause
exit /b 1
:fail
echo Build failed. Please copy the error output for troubleshooting.
pause
exit /b 1
