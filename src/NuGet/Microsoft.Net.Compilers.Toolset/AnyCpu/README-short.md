# C-Sharp-V.Compilers.Toolset

This package contains the C#V compiler, a fork of the [Roslyn](https://github.com/dotnet/roslyn) C# compiler dedicated to code verification. A project that references this package is compiled with the C#V compiler instead of the one of the .NET SDK, by `dotnet build` and by MSBuild.

The C#V compiler is not published or supported by Microsoft or the .NET Foundation.

## Usage

Reference the package in the project file, with `PrivateAssets` set to `all` so that it does not flow to the projects that reference yours:

```xml
<PackageReference Include="C-Sharp-V.Compilers.Toolset" Version="VERSION" PrivateAssets="all" />
```

The package also sets the `build_with_csharpv` MSBuild property to `true`, and makes it visible to analyzers, so that the C#V analyzer knows the project is compiled with the C#V compiler.

## Features

In C#V, preconditions and postconditions describe code contracts, in the `<precondition>` and `<postcondition>` tags of documentation comments. The compiler adds:

+ The `result` keyword, the value returned by a method, in postconditions.
+ The `implies` operator: `a implies b` is `!a || b`.
+ The `old` operator, the value of an expression when the method was entered, in postconditions.

More details are in the [repository](https://github.com/C-Sharp-V/roslyn).
