# C#V compiler

## Version numbers

C#V packages use a four-part version: the first three parts are the Roslyn version a branch is based on, and the fourth part is the C#V feature level.

- Each Roslyn version has its own branch, `csharpv/main-X.Y` (for example `csharpv/main-5.3`, `csharpv/main-5.12`). `csharpv/main` follows the most recent one.
- The fourth part is shared by all branches: the same C#V release is `5.3.0.6`, `5.6.0.6`, `5.9.0.6` and `5.12.0.6`. It is not a separate build counter for each branch.
- When a change is released, the fourth part is raised to the same new value in every branch that gets the change.
- A branch that does not get the change keeps its number, so a branch may skip values: `5.3.0.6` can be followed by `5.3.0.8`. Do not raise its number only to keep it in step.
- Within a branch, the fourth part never decreases.

This replaces, for this repository, the general rule that the fourth part is a build number incremented by one each time the version changes.

The version appears in:

- `BuildAndTestCompiler.bat`: `VersionPrefix`.
- `README.md`: the `PackageReference` examples and the `/p:VersionPrefix` argument of the build command.
