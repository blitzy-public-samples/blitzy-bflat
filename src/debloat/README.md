# debloat

`debloat` is a small .NET console tool that the CI workflow runs on the `lib/` tree of each built [layout](../../docs/architecture/arc42.md#12-glossary), collapsing per-target copies of identical assemblies into one copy in their common parent directory [src/debloat/Program.cs:L26-82], [.github/workflows/cicd.yml:L40-45]. It is a build-pipeline utility, not part of the compiler: no bflat source or project file refers to it [`git grep -n debloat 5c2a614 -- . ':!src/debloat'`: only .github/workflows/cicd.yml lines 42-45].

## Purpose

`debloat` is a CI-time layout compactor. In each directory of the tree it is given, it moves every `*.dll` whose normalised bytes are identical in every eligible subdirectory up one level, then deletes the duplicates [src/debloat/Program.cs:L26-82]. An assembly that several targets share is therefore stored once, in the directory above their per-target folders [src/debloat/Program.cs:L66-79].

## Key components

- `Program.cs` carries the AGPL header [src/debloat/Program.cs:L1-15] and declares no type or namespace, only top-level statements and two local functions [`git grep -n -E "\b(class|struct|namespace|record|interface|enum)\b" 5c2a614 -- src/debloat`: no match]:
  - the top-level statement `Merge(args[0]);`, which is the whole entry point [src/debloat/Program.cs:L24];
  - the local function `Merge(string directory)`, the recursive compactor [src/debloat/Program.cs:L26-82];
  - the local function `SanitizedAssemblyBytes(string fileName)`, which returns an assembly's bytes, read into memory, with the build-specific fields cleared [src/debloat/Program.cs:L84-98].
- `debloat.csproj` is an SDK-style executable project [src/debloat/debloat.csproj:L1-8].

Both local functions carry `///` comments, which C# does not emit as API documentation because they are local functions; this is accepted as [R-23](../../docs/architecture/arc42.md#r-23).

## Place in the architecture

`debloat` is the debloat building block of [arc42 chapter 5](../../docs/architecture/arc42.md#5-building-block-view) and belongs to the build pipeline only:

- The workflow's "Debloat the libs" step runs it after the `BuildLayouts` build steps [.github/workflows/cicd.yml:L34-39] and before the symbol preparation and archiving steps [.github/workflows/cicd.yml:L46-74]. The step has no `if:` condition, so it runs in both CI and CD mode [.github/workflows/cicd.yml:L40-45]. The archived layouts are therefore the compacted ones [.github/workflows/cicd.yml:L65-74], and the CI-mode test step runs after it [.github/workflows/cicd.yml:L116-118].
- It is invoked once per host layout `lib/` directory, for `windows-x64`, `windows-arm64`, `linux-glibc-x64` and `linux-glibc-arm64` [.github/workflows/cicd.yml:L42-45]. The [workflow](../../.github/workflows/cicd.yml) is its only caller [`git grep -n debloat 5c2a614 -- . ':!src/debloat'`: only .github/workflows/cicd.yml lines 42-45].
- The `lib/` trees it compacts hold the per-target libraries that `ExtractLibraries` unzips into `lib/` under each target's `LibPath` [src/bflat/bflat.csproj:L159-172], with one `LibPath` per supported target [src/bflat/bflat.csproj:L65-83], plus the ZeroLib builds written as `lib/<os>/<arch>/zerolib.dll` [src/bflat/bflat.csproj:L234-247].
- Moving a shared assembly up one level keeps it visible to the compiler: unless `BFLAT_LIB` replaces it, the reference search of `bflat build` lists the target library directory and each of its ancestors up to `lib/` [src/bflat/BuildCommand.cs:L355-388] and collects the reference assemblies of every directory on that list, `*.dll` for the .NET library or `zerolib.dll` for ZeroLib [src/bflat/BuildCommand.cs:L134-144], [src/bflat/BuildCommand.cs:L397-405].
- It has no compile-time or run-time role in bflat: the compiler never invokes it, and the only reference to it outside its own folder is the workflow step (the search above).

## Dependencies

- .NET, with the target framework `net10.0` [src/debloat/debloat.csproj:L5]. The code imports the namespaces `System`, `System.Collections.Generic`, `System.Collections.Immutable`, `System.IO`, `System.Reflection.Metadata` and `System.Reflection.PortableExecutable` [src/debloat/Program.cs:L17-22]; `PEReader` and `MetadataReader` from the last two locate the fields that are cleared before comparison [src/debloat/Program.cs:L88-96].
- No package reference [`git grep -n PackageReference 5c2a614 -- src/debloat`: no match] and no project reference [`git grep -n ProjectReference 5c2a614 -- src/debloat`: no match], so every namespace above comes from the .NET framework itself; the project file holds only the SDK and two properties [src/debloat/debloat.csproj:L1-8].
- Running it with `dotnet run` needs a .NET 10 SDK, which the workflow installs with `actions/setup-dotnet` [.github/workflows/cicd.yml:L25-29].
- Its input is a built layout, so the `BuildLayouts` steps must run first [.github/workflows/cicd.yml:L34-45].

## Main use cases

The one use case is compacting a layout's `lib/` tree after `BuildLayouts` has built it. The workflow runs this command, with paths relative to the repository root, for the `linux-glibc-x64` layout [.github/workflows/cicd.yml:L44], and the same command for each of the four host layouts [.github/workflows/cicd.yml:L42-45]:

```console
$ dotnet run --project src/debloat/debloat.csproj layouts/linux-glibc-x64/lib
```

The argument follows the layout convention `layouts/<host>/lib`: each host layout is written to its `<host>` folder under `LayoutsDirectory` [src/bflat/bflat.csproj:L193], [src/Directory.Build.props:L3], and the target libraries are unzipped into `lib/` inside it [src/bflat/bflat.csproj:L163-164], [src/bflat/bflat.csproj:L204]. The command needs the layouts to exist; it is documented here and was not run for this documentation. It changes the tree in place and keeps no backup (see Known limitations).

## Configuration

- One positional argument, the directory to compact, normally a layout's `lib/` directory [src/debloat/Program.cs:L24].
- No options or flags: `args[0]` is the only argument the program reads [`git grep -n -w args 5c2a614 -- src/debloat`: only src/debloat/Program.cs line 24].
- No environment variable [`git grep -n GetEnvironmentVariable 5c2a614 -- src/debloat`: no match].
- No MSBuild property beyond `OutputType` and `TargetFramework` [src/debloat/debloat.csproj:L3-6]. The repository-wide `LayoutsDirectory` [src/Directory.Build.props:L3] is declared for all projects but not used by this one [`git grep -n LayoutsDirectory 5c2a614 -- src/debloat`: no match].

## Data flows

`Merge` processes one directory at a time, in this order [src/debloat/Program.cs:L26-82]:

1. It first recurses into every subdirectory, so the deepest levels are merged before their parents [src/debloat/Program.cs:L28-29]. A file promoted from a deeper level is then directly inside a subdirectory of the current level and can be promoted again [src/debloat/Program.cs:L28-29], [src/debloat/Program.cs:L40].
2. For the current directory, the eligible subdirectories are all except those whose full path contains both `windows` and `x86` [src/debloat/Program.cs:L33-37]; the source comment gives the reason only as "x86 Windows is hacked up" [src/debloat/Program.cs:L35].
3. The candidates are the `*.dll` files directly inside each eligible subdirectory, grouped by file name, and a group qualifies only when it holds one file per eligible subdirectory [src/debloat/Program.cs:L40-52]. With exactly one eligible subdirectory every `*.dll` in it qualifies, because there is nothing to compare it with [src/debloat/Program.cs:L49-56].
4. The copies of a group are compared byte for byte after `SanitizedAssemblyBytes` clears the COFF header time stamp, the first occurrence of the module MVID, the data of each debug directory entry and, when its file offset resolves, the debug directory table [src/debloat/Program.cs:L54-64], [src/debloat/Program.cs:L84-98]. The first mismatch leaves the whole group in place [src/debloat/Program.cs:L59-63]. The normalisation happens in memory only, and the files on disk keep their bytes [src/debloat/Program.cs:L86], [src/debloat/Program.cs:L97].
5. On a full match, the first copy moves up into the current directory, with its `.pdb` only if one exists, and the other copies and any `.pdb` beside them are deleted [src/debloat/Program.cs:L66-79].

It writes no console output, so the workflow log does not show which files moved [`git grep -n -E "Console\.|Environment\." 5c2a614 -- src/debloat`: no match].

## Design patterns

- Depth-first, post-order recursion: every subdirectory is compacted before its parent [src/debloat/Program.cs:L28-29].
- Equality of normalised bytes, which is not content-addressed storage: no hash or index is kept, and the copies are compared directly with `SequenceEqual` [src/debloat/Program.cs:L54-64].
- Reliance on deterministic outputs: copies merge only when every byte outside the cleared fields matches [src/debloat/Program.cs:L84-98], and the ZeroLib builds in the tree use `--deterministic` [src/bflat/bflat.csproj:L234-247]; see [arc42 §8.4](../../docs/architecture/arc42.md#84-determinism).

## Known limitations

- There is no argument validation: `Merge(args[0])` runs without checking that an argument was given or that the directory exists [src/debloat/Program.cs:L24].
- The operation is destructive and has no dry-run mode: matching files are moved and their duplicates deleted in place [src/debloat/Program.cs:L66-79].
- The Windows x86 exclusion is a substring match on the whole path, not on the directory name, so every subdirectory whose path contains both `windows` and `x86` anywhere is skipped [src/debloat/Program.cs:L35-37].
- Every candidate file is read fully into memory for the comparison [src/debloat/Program.cs:L86].
- A file missing from any eligible subdirectory is never merged, even when the copies that do exist are identical [src/debloat/Program.cs:L51-52].

The project-wide debts and risks are listed in [arc42 chapter 11](../../docs/architecture/arc42.md#11-risks-and-technical-debt).
