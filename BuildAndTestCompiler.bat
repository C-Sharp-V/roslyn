@echo off
rem Restores and builds the compiler, then runs its .NET Core tests under the en-US culture.
rem Some tests expect messages in the language of the regional format, while the compiler
rem writes them in the display language, so they fail when the two differ.
setlocal
cd /d "%~dp0"

rem Release or Debug.
set "Configuration=Release"

rem Version of the packages, before the -dev suffix. Increment the fourth part to publish a new package.
set "VersionPrefix=5.7.0.1"

for /f "usebackq delims=" %%c in (`powershell -NoProfile -Command "(Get-Culture).Name"`) do set "OriginalCulture=%%c"
if not defined OriginalCulture (
    echo Cannot read the current culture.
    exit /b 1
)

call Restore.cmd
if errorlevel 1 goto :BuildFailed

rem The VS insertion step only applies to official builds, and fails when only the compiler is built.
call Build.cmd -configuration %Configuration% -solution Compilers.slnf /p:UsingToolVisualStudioIbcTraining=false /p:VersionPrefix=%VersionPrefix%
if errorlevel 1 goto :BuildFailed

rem The repack step creates copies of the packages with a stable version, and rejects a version with four parts.
call Build.cmd -pack -configuration %Configuration% -solution Compilers.slnf /p:UsingToolVisualStudioIbcTraining=false /p:VersionPrefix=%VersionPrefix% /p:UsingToolNuGetRepack=false
if errorlevel 1 goto :BuildFailed

echo Switching the culture from %OriginalCulture% to en-US for the tests.
powershell -NoProfile -Command "Set-Culture en-US"
set "HasFailures=0"

rem Each test process starts after the switch, so it runs with the new culture.
powershell -ExecutionPolicy ByPass -NoProfile -File eng\build.ps1 -testCoreClr -testCompilerOnly -configuration %Configuration%
if errorlevel 1 set "HasFailures=1"

rem The compiler server tests are not matched by the -testCompilerOnly filter.
.dotnet\dotnet.exe artifacts\bin\RunTests\%Configuration%\net10.0\RunTests.dll --dotnet .dotnet\dotnet.exe --logs artifacts\log\%Configuration% --configuration %Configuration% --runtime core --include "^VBCSCompiler\.UnitTests$" --html --arch x64
if errorlevel 1 set "HasFailures=1"

echo Restoring the culture to %OriginalCulture%.
powershell -NoProfile -Command "Set-Culture %OriginalCulture%"

if "%HasFailures%"=="1" (
    echo Some tests failed. The results are in artifacts\TestResults\%Configuration%.
    exit /b 1
)

echo All tests passed.
exit /b 0

:BuildFailed
echo The restore, the build or the pack failed.
exit /b 1
