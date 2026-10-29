@echo off
rem Removes the outputs of the build, the pack and the tests, and keeps the results of the restore:
rem the .NET SDK in .dotnet, the Arcade toolset in artifacts\toolset, and the NuGet files in artifacts\obj.
setlocal
cd /d "%~dp0"

rem Builds and test runs can leave compiler servers running from the build outputs, which lock their files.
powershell -NoProfile -Command "Get-CimInstance Win32_Process | Where-Object { ($_.Name -eq 'dotnet.exe' -or $_.Name -eq 'VBCSCompiler.exe') -and $_.CommandLine -like '*%CD%\artifacts\*' } | ForEach-Object { Stop-Process -Id $_.ProcessId -Force }"

for %%d in (bin log OptProf packages TestResults tmp VSSetup VSSetup.obj) do (
    if exist "artifacts\%%d" rd /s /q "artifacts\%%d"
)

rem Each project folder in artifacts\obj keeps its restore files, and loses its build files in Debug and Release.
for /d %%p in (artifacts\obj\*) do (
    if exist "%%p\Debug" rd /s /q "%%p\Debug"
    if exist "%%p\Release" rd /s /q "%%p\Release"
)

if exist "artifacts\bin" goto :CleanFailed
if exist "artifacts\packages" goto :CleanFailed
if exist "artifacts\TestResults" goto :CleanFailed

echo The build outputs have been removed.
exit /b 0

:CleanFailed
echo Some files could not be removed. Close the programs that use them, then run this batch file again.
exit /b 1
