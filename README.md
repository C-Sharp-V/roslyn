# C#V - Roslyn

This repository contains a fork of the .NET [Roslyn][] compiler. The README of the original repository is in [Roslyn.README.md](Roslyn.README.md).

If you're looking to *use* the C#V compiler in a project, see the section below. If you're looking to *build* the compiler, see [Requirements for building the compiler](#requirements-for-building-the-compiler) and the rest of this document.

## Using the C#V compiler in a project

The features that C#V adds to C# are listed in [New features](#new-features).

Reference the package in the project file:

```xml
<PackageReference Include="C-Sharp-V.Compilers.Toolset" Version="5.12.0.5-dev" PrivateAssets="all" />
```

The package also sets the `build_with_csharpv` MSBuild property to `true`, and makes it visible to analyzers, so that the C#V analyzer knows the project is compiled with the C#V compiler. Nothing has to be added to the project for this.

Visual Studio uses this compiler to build the project, but not in the editor: IntelliSense and live errors come from the compiler included in Visual Studio. New syntax is reported as an error in the editor even when the build succeeds.

### Choosing the version

There is one package for each Roslyn version shipped in a band of the .NET SDK: `5.3.0.N`, `5.6.0.N`, `5.9.0.N` and `5.12.0.N`. The fourth part `N` is the C#V feature level, the same in all of them: `5.6.0.5` and `5.12.0.5` contain the same C#V features.

The package replaces the compiler, but the analyzers and source generators still come from the .NET SDK. An analyzer or a generator built against a more recent Roslyn than the compiler does not run, and the build reports warning CS9057. Choose the package from the SDK that builds the project, with `global.json` or the most recent SDK installed:

| .NET SDK | Roslyn of the SDK | Package |
|---|---|---|
| 10.0.1xx | 5.0 | `5.3.0.N` |
| 10.0.2xx | 5.3 | `5.3.0.N` |
| 10.0.3xx | 5.6 | `5.6.0.N` |
| 10.0.4xx | 5.9 | `5.9.0.N` |
| 11.0.1xx (Visual Studio 18.12) | 5.12 | `5.12.0.N` |

All these versions compile C# 14 and target .NET 10. Visual Studio builds with the same SDK as `dotnet build`, so both choose the same package.

The project can choose the package itself from the version of the SDK, in the project file or in `Directory.Build.targets`:

```xml
<PropertyGroup>
  <CSharpVCompilerVersion Condition="$([MSBuild]::VersionGreaterThanOrEquals('$(NETCoreSdkVersion)', '11.0.100'))">5.12.0.5</CSharpVCompilerVersion>
  <CSharpVCompilerVersion Condition="'$(CSharpVCompilerVersion)' == '' and $([MSBuild]::VersionGreaterThanOrEquals('$(NETCoreSdkVersion)', '10.0.400'))">5.9.0.5</CSharpVCompilerVersion>
  <CSharpVCompilerVersion Condition="'$(CSharpVCompilerVersion)' == '' and $([MSBuild]::VersionGreaterThanOrEquals('$(NETCoreSdkVersion)', '10.0.300'))">5.6.0.5</CSharpVCompilerVersion>
  <CSharpVCompilerVersion Condition="'$(CSharpVCompilerVersion)' == ''">5.3.0.5</CSharpVCompilerVersion>
</PropertyGroup>

<ItemGroup>
  <PackageReference Include="C-Sharp-V.Compilers.Toolset" Version="$(CSharpVCompilerVersion)-dev" PrivateAssets="all" />
</ItemGroup>
```

+ Machines with different SDKs restore different packages. A `packages.lock.json` then differs between them, and a restore in locked mode fails: pin the SDK in `global.json` to avoid it.
+ An SDK more recent than the table, such as 11.0.2xx, gets the last package of the list. If a generator of that SDK reports CS9057, a package for its Roslyn version is needed.

### New features

In C#V, preconditions and postconditions describe code contracts, in the `<precondition>` and `<postcondition>` tags of documentation comments. The compiler adds:

+ The `result` keyword, the value returned by a method, in postconditions. Specification [here](/C-Sharp-V/Doc/ResultKeyword-Specification.md).
+ The `implies` operator: `a implies b` is `!a || b`. Specification [here](/C-Sharp-V/Doc/ImpliesOperator-Specification.md).
+ The `old` operator, the value of an expression when the method was entered, in postconditions. Specification [here](/C-Sharp-V/Doc/OldOperator-Specification.md).

## Requirements for building the compiler

You need to have Visual Studio 2026 installed, with the following components:
+ .NET Desktop Development
+ Visual Studio extension development
+ .NET Framework 4.7.2 targeting pack

You also need:
+ Long paths enabled in Windows. To enable them, run this command in an administrator terminal, then restart:
  ```
  reg add HKLM\SYSTEM\CurrentControlSet\Control\FileSystem /v LongPathsEnabled /t REG_DWORD /d 1 /f
  ```
+ About 35 GB of free disk space: 3 GB for the clone, and about 30 GB for the build outputs once the whole solution has been built at least once.

You do not need to install a specific .NET SDK. The restore downloads the version set in `global.json` (10.0.106) to the `.dotnet` folder of the repository. Do not use `dotnet build` from the repository root with your own SDK, use the scripts instead.

A [Dev Drive][] is recommended. A build writes hundreds of thousands of files, and Windows Defender scans them in a lighter mode on a Dev Drive, which makes builds and tests much faster.

## How to install

### 1. Create a Dev Drive (optional)

Creating a Dev Drive requires administrator rights.
1. Open Settings > System > Storage > Advanced storage settings > Disks & volumes.
2. Click **Create Dev Drive** > **Create new VHD**.
3. Choose a name (`DevDrive`), a location (`C:\DevDrive\`), a size of about 150 GB, the **VHDX** format and **Dynamically expanding**, so that it only uses the space it actually needs.
4. Initialize it as **GPT**.
5. Give it a label and a drive letter (`D:`), then click **Format**.

To check that the drive is trusted, run `fsutil devdrv query D:` in an administrator terminal.

Then move the NuGet caches to the Dev Drive, and restart your terminals and Visual Studio:
```
setx NUGET_PACKAGES D:\packages\nuget
setx NUGET_HTTP_CACHE_PATH D:\packages\nuget-http
```

### 2. Clone the repository

Clone the repository with long paths enabled, on the Dev Drive if you created one:
```
git clone -c core.longpaths=true https://github.com/C-Sharp-V/roslyn.git D:\C-Sharp-V\roslyn
```

To merge changes from the original repository later, add it as a remote, and let git remember how conflicts were resolved:
```
cd /d D:\C-Sharp-V\roslyn
git remote add upstream https://github.com/dotnet/roslyn.git
git config rerere.enabled true
```

### 3. Build and test

Run the `BuildAndTestCompiler.bat` batch file from the repository folder. This will:
+ Restore the solution, which downloads the .NET SDK and the NuGet packages.
+ Build a Release version of the compiler only (`Compilers.slnf`), not the IDE or the Visual Studio extensions. To build a Debug version instead, change `Configuration` at the beginning of the batch file.
+ Create the compiler NuGet packages.
+ Run the compiler tests on .NET Core, and the compiler server tests.

The tests run with the culture temporarily set to `en-US`, and the original culture is restored afterwards. Some tests expect messages in the language of the regional format, while the compiler writes them in the display language, so they fail when the two are different. If you stop the batch file with Ctrl+C during the tests, restore your culture yourself, for example with `powershell -Command "Set-Culture fr-FR"`.

The first run takes about 15 minutes. Test results are in `artifacts\TestResults\Release`.

### Clean the build outputs

Run the `CleanCompilerBuild.bat` batch file from the repository folder to remove what the build, the pack and the tests created: the compiled files, the packages, the test results and the logs, for both the Debug and Release configurations. It also removes the outputs of a build of the whole solution.

The results of the restore are kept: the .NET SDK in `.dotnet`, the build tools in `artifacts\toolset`, and the NuGet files of each project in `artifacts\obj`. The NuGet cache is not changed either.

Compiler servers started by a build or by the tests keep running for a few minutes and lock their files, so the batch file stops those that run from the `artifacts` folder before removing it. If some files still cannot be removed, close the programs that use them, such as Visual Studio, and run the batch file again.

## How to use a locally built package

The batch file creates the `C-Sharp-V.Compilers.Toolset` package in `artifacts\packages\Release\Shipping`. A project that references this package is compiled with this compiler instead of the one of the .NET SDK, by `dotnet build` and by MSBuild.

To create the package without running the tests, run this command from the repository folder:
```
Build.cmd -pack -configuration Release -solution Compilers.slnf /p:UsingToolVisualStudioIbcTraining=false /p:VersionPrefix=5.12.0.5 /p:UsingToolNuGetRepack=false
```

Add a `nuget.config` file next to the project or its solution, with the folder of the package as a source:
```xml
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <add key="CSharpV-Roslyn" value="D:\C-Sharp-V\roslyn\artifacts\packages\Release\Shipping" />
  </packageSources>
</configuration>
```

Then reference the package in the project file:
```xml
<PackageReference Include="C-Sharp-V.Compilers.Toolset" Version="5.12.0.5-dev" PrivateAssets="all" />
```

The package also sets the `build_with_csharpv` MSBuild property to `true`, and makes it visible to analyzers, so that the C#V analyzer knows the project is compiled with the C#V compiler. Nothing has to be added to the project for this.

Notes:
+ The version of the package is set by `VersionPrefix` at the beginning of the batch file, followed by `-dev`. To publish a new package, increment the fourth part of `VersionPrefix`, then update the version in the projects that use it. NuGet keeps the first copy of a version it restores in its cache, so a package created again with the same version is not used: in that case, delete the `c-sharp-v.compilers.toolset\<version>` folder of the NuGet cache (`D:\packages\nuget` if you moved it to the Dev Drive, `%USERPROFILE%\.nuget\packages` otherwise) before building the project. The compiler server of the package keeps running for a few minutes after a build and locks this folder: `dotnet build-server shutdown` does not stop it, so wait, or end the `dotnet.exe` process that runs `VBCSCompiler.dll` from this folder.
+ When the version of Roslyn changes after merging changes from the original repository (in `eng\Versions.props`), update the first three parts of `VersionPrefix`.
+ Visual Studio uses this compiler to build the project, but not in the editor: IntelliSense and live errors come from the compiler included in Visual Studio. New syntax is reported as an error in the editor even when the build succeeds.
+ To create a Debug package, which is slower but easier to debug, use `-configuration Debug` in the command. The package is then in `artifacts\packages\Debug\Shipping`.

## Differences with the original repository

This fork differs from the original repository in the following ways:
+ Additional files: this README, and the `BuildAndTestCompiler.bat` and `CleanCompilerBuild.bat` batch files that build, test and clean the compiler.
+ Tests that check the version of the compiler accept a four-part version, such as `5.12.0.1`. Roslyn uses three-part versions, and these tests failed with the version numbers of C#V.
+ The `Microsoft.Net.Compilers.Toolset` package is published as `C-Sharp-V.Compilers.Toolset`, with its own authors, copyright, icon, description and readme (`README-short.md`).
+ The props files of the `Microsoft.Net.Compilers.Toolset` packages set the `build_with_csharpv` property and make it visible to analyzers, so that the C#V analyzer can detect the C#V compiler.
+ The changes described in [New features](#new-features).

[Roslyn]: https://github.com/dotnet/roslyn
[Dev Drive]: https://learn.microsoft.com/windows/dev-drive/
