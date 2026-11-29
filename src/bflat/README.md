# bflat

This folder holds the bflat compiler executable, a `net10.0` console project [src/bflat/bflat.csproj:L4-6] that fuses Roslyn and ILCompiler, so that one process emits the C# compilation into memory and hands it straight to the native code generator [src/bflat/BuildCommand.cs:L254-257], [src/bflat/BflatTypeSystemContext.cs:L29-46]. Its project file, `bflat.csproj`, also builds the shipped layouts: it downloads the pinned runtime and toolchain archives, compiles bflat with bflat for every supported host and builds ZeroLib [src/bflat/bflat.csproj:L185-250]. Terms such as layout, ZeroLib and NativeAOT are defined in [the glossary](../../docs/architecture/arc42.md#12-glossary).

## Purpose

The module is the CLI host and both compile paths. `build` turns C# sources into a native executable, shared library or `.efi` image [src/bflat/BuildCommand.cs:L146-1069]; `build-il` turns them into an IL assembly only [src/bflat/ILBuildCommand.cs:L62-129]; the root command adds `--info` and `-v` [src/bflat/Program.cs:L46-85]. Roslyn and, for `build`, ILCompiler run inside the one bflat process; `build` reaches the linker and the symbol tool only as child processes [src/bflat/BuildCommand.cs:L1024-1066].

## Key components

| File | Building block | Role |
| --- | --- | --- |
| `Program.cs` | CLI host | Launcher re-exec of a symlinked launch [src/bflat/Program.cs:L32-42], root command and verbs [src/bflat/Program.cs:L46-85], release-build error boundary around `parser.Invoke` [src/bflat/Program.cs:L87-100] |
| `CommandBase.cs` | CLI host | Verb adapter: a synchronous `ICommandHandler` whose `Invoke` and `InvokeAsync` forward to the abstract `Handle` [src/bflat/CommandBase.cs:L21-26] |
| `CommonOptions.cs` | Option catalogue | Shared options [src/bflat/CommonOptions.cs:L26-74], output naming [src/bflat/CommonOptions.cs:L76-87], `HomePath` [src/bflat/CommonOptions.cs:L89], input, reference and resource discovery [src/bflat/CommonOptions.cs:L91-141], and the `BuildTargetType`, `StandardLibType` and `TargetOS` enums [src/bflat/CommonOptions.cs:L144-164] |
| `ILBuildCommand.cs` | C# front end | `CSharpCompilation` with predefined symbols and output kind [src/bflat/ILBuildCommand.cs:L131-247]; the `build-il` verb [src/bflat/ILBuildCommand.cs:L62-129] |
| `BuildCommand.cs` | Native compilation engine; link and symbol stage | The `build` verb [src/bflat/BuildCommand.cs:L93-132]; type system, policies, optional scanner, RyuJIT object file and exports file [src/bflat/BuildCommand.cs:L333-797]; `lld` command lines [src/bflat/BuildCommand.cs:L800-1038], intermediate cleanup and `.dwo` split [src/bflat/BuildCommand.cs:L1040-1066] |
| `BflatTypeSystemContext.cs` | Type-system bridge | In-memory PE and PDB registered as the compiled module [src/bflat/BflatTypeSystemContext.cs:L29-46] |
| `ConfigurablePInvokePolicy.cs` | Interop policy | Direct versus lazy P/Invoke [src/bflat/ConfigurablePInvokePolicy.cs:L19-79], [src/bflat/ConfigurablePInvokePolicy.cs:L142-171] |
| `InstructionSetHelpers.cs` | ISA configurator | Target-architecture parsing and `-m` instruction-set configuration, including `native` [src/bflat/InstructionSetHelpers.cs:L20-315] |
| `PerfWatch.cs` | Phase timer (no building block of its own) | Times a named phase and prints its duration only when timing is enabled [src/bflat/PerfWatch.cs:L20-50] |
| `bflat.csproj` | Layout builder | Download, extraction, self-hosting and ZeroLib builds [src/bflat/bflat.csproj:L98-256] |

`ConfigurablePInvokePolicy.cs` and `InstructionSetHelpers.cs` carry the .NET Foundation MIT header [src/bflat/ConfigurablePInvokePolicy.cs:L1-2], [src/bflat/InstructionSetHelpers.cs:L1-2]; the other seven source files carry the AGPL header in lines 1 to 15, for example [src/bflat/Program.cs:L1-15].

## Place in the architecture

The files map onto nine building blocks of [arc42 chapter 5](../../docs/architecture/arc42.md#5-building-block-view): `Program.cs` and `CommandBase.cs` form the CLI host, `CommonOptions.cs` the option catalogue, `ILBuildCommand.cs` the C# front end, `BflatTypeSystemContext.cs` the type-system bridge, `ConfigurablePInvokePolicy.cs` the interop policy and `InstructionSetHelpers.cs` the ISA configurator; `BuildCommand.cs` holds both the native compilation engine and the link and symbol stage; `bflat.csproj` is the layout builder. The compiler reaches ZeroLib, the reference assemblies and the target libraries through the layout rooted at `HomePath` [src/bflat/CommonOptions.cs:L89], [src/bflat/CommonOptions.cs:L99-120], [src/bflat/BuildCommand.cs:L352-406], or through a library path that `BFLAT_LIB` substitutes [src/bflat/BuildCommand.cs:L355-356]. Other projects consume the built compiler, not this project: no project in `src` declares a `ProjectReference` [`git grep -n ProjectReference 5c2a614 -- src`: no match], and the shared `layouts/` folder is rooted by `LayoutsDirectory` [src/Directory.Build.props:L3]; CI runs `debloat` on the `layouts/` folders after `BuildLayouts` [.github/workflows/cicd.yml:L34-45].

Proposal: in the proposed bflat build service on AKS, this compiler runs unchanged as the entry process of one Kubernetes Job per compile; see [arc42 §5.4](../../docs/architecture/arc42.md#54-target-building-blocks-proposal).

## Dependencies

Package references, all prerelease versions:

- `BFlat.Compiler` 10.0.0-rc.1.25527.1 [src/bflat/bflat.csproj:L13], [src/bflat/bflat.csproj:L34], a package built out of the `bflattened/runtime` repository [BUILDING.md:L5].
- `Microsoft.CodeAnalysis.CSharp` 5.0.0-2.final, the Roslyn C# compiler [src/bflat/bflat.csproj:L19], [src/bflat/bflat.csproj:L35].
- `System.CommandLine` 2.0.0-beta4.22272.1, the command-line parser [src/bflat/bflat.csproj:L36].

Run-time tools and files, all read from the layout under `HomePath`:

- `bin/lld`, the linker [src/bflat/BuildCommand.cs:L806-812], and `bin/llvm-objcopy`, the symbol tool [src/bflat/BuildCommand.cs:L1051-1056], both extracted from the `compiler-<host>` archive [src/bflat/bflat.csproj:L134-146].
- The native library `jitinterface_<arch>`, loaded from the application directory only for `-m native` [src/bflat/InstructionSetHelpers.cs:L88-96]. Assumption: it ships in the `bflat-compiler-native-<host>` archive that is extracted to the layout root [src/bflat/bflat.csproj:L123-132] (reason: the archive contents are not in the repository).
- `ref/` reference assemblies, including ZeroLib's `ref/zerolib.dll` for `--stdlib:zero` [src/bflat/CommonOptions.cs:L99-120].
- `lib/<os>/<arch>` target library directories, with a `<libc>` subdirectory for Linux [src/bflat/BuildCommand.cs:L352-406], passed to `lld` as library search paths [src/bflat/BuildCommand.cs:L827-830], [src/bflat/BuildCommand.cs:L904-909].
- `WindowsAPIs.txt` at the layout root, read for Windows targets [src/bflat/BuildCommand.cs:L490-492].

The compiler has no networking code [`git grep -n -E "using System\.Net|HttpClient|WebClient|TcpClient|new Socket" 5c2a614 -- "src/bflat/*.cs"`: no match]; it works on local files and child processes only.

Build-time inputs come from two separate sources. `BFlat.Compiler` is restored from the GitHub Packages feed [src/bflat/bflat.csproj:L34], [BUILDING.md:L13], which requires an authenticated account even for reads [BUILDING.md:L5]. The pinned release ZIPs, 21 distinct archives across the four hosts [src/bflat/bflat.csproj:L85-96], [src/bflat/bflat.csproj:L201-207], are downloaded from the GitHub Releases of `bflattened/runtime` and `bflattened/blobs` [src/bflat/bflat.csproj:L14], [src/bflat/bflat.csproj:L17] by the `DownloadRuntimeArtifacts` and `DownloadBlobs` targets, only when the versioned ZIP is absent from the download cache [src/bflat/bflat.csproj:L101-121]. The .NET SDK is a bootstrap-only dependency [BUILDING.md:L3].

## Main use cases

Each command below is supported by the cited verb, option and file declarations; none was run for this documentation. The `build` options are declared at [src/bflat/BuildCommand.cs:L46-132], the `build-il` options at [src/bflat/ILBuildCommand.cs:L38-60] and the shared ones at [src/bflat/CommonOptions.cs:L26-74].

A native executable comes from one source file [README.md:L8-10], [samples/HelloWorld/README.md:L7-9]; with no file list, every `*.cs` under the current directory is compiled instead [src/bflat/CommonOptions.cs:L91-97]:

```console
$ bflat build hello.cs
```

A shared library is produced when the sources have no entry point and `--target` is not given [src/bflat/BuildCommand.cs:L237-248], [samples/DynamicLibrary/README.md:L5-9]:

```console
$ bflat build library.cs
```

Cross-compilation selects the target with `--os`, `--arch` and `--libc` [src/bflat/BuildCommand.cs:L68-81], and `--os` and `--arch` are parsed at [src/bflat/BuildCommand.cs:L184-205]; the first line is the README example [README.md:L12], and the second targets the `linux-bionic-arm64` layout libraries [src/bflat/bflat.csproj:L80-82], [README.md:L26]:

```console
$ bflat build hello.cs --os:windows
$ bflat build hello.cs --os:linux --arch:arm64 --libc:bionic
```

A size-optimised build turns off reflection, stack-trace data, globalization and exception messages, favours code size, drops position independence and splits the debug information [README.md:L60-107], [samples/MinimalSize/README.md:L5-7]:

```console
$ bflat build minimalsize.cs --no-reflection --no-stacktrace-data --no-globalization --no-exception-messages -Os --no-pie --separate-symbols
```

ZeroLib replaces the .NET standard library with `--stdlib:zero` [src/bflat/CommonOptions.cs:L37-39], [samples/Snake/README.md:L13-15], and UEFI is supported only with ZeroLib [README.md:L28]; the Snake sample builds a UEFI boot application from its folder [samples/Snake/README.md:L27-30]:

```console
$ bflat build --stdlib:zero
$ mkdir -p efi/boot
$ bflat build --stdlib:zero --os:uefi -o:efi/boot/bootx64.efi
```

`build-il` stops after Roslyn and writes an IL assembly, optimised with `-O` [src/bflat/ILBuildCommand.cs:L38-60]; without `-o` the file is named after the first input, or else the current directory, with `.exe` when an entry point exists and `.dll` otherwise [src/bflat/ILBuildCommand.cs:L73-76], [src/bflat/ILBuildCommand.cs:L89-97]:

```console
$ bflat build-il hello.cs -O
```

`--info` prints the .NET runtime and C# compiler versions recorded in the assembly metadata [src/bflat/Program.cs:L53-74], [src/bflat/bflat.csproj:L22-31], and `-v` prints the version [src/bflat/Program.cs:L82]:

```console
$ bflat --info
$ bflat -v
```

The layouts are built from source with the `BuildLayouts` target [src/bflat/bflat.csproj:L185-250], [BUILDING.md:L43], which first needs the authenticated package restore [BUILDING.md:L5-24] and writes one layout per host under `layouts/` [src/Directory.Build.props:L3], [BUILDING.md:L46]:

```console
$ dotnet build src/bflat/bflat.csproj -t:BuildLayouts
```

The samples show these uses end to end: [HelloWorld](../../samples/HelloWorld/README.md), [DynamicLibrary](../../samples/DynamicLibrary/README.md), [MinimalSize](../../samples/MinimalSize/README.md), [Snake](../../samples/Snake/README.md) and [Sokol](../../samples/Sokol/README.md).

## Configuration

The table names each setting with its kind, where it is declared or read, and its effect; it never gives a value. Command-line options are not repeated here; they are declared at [src/bflat/BuildCommand.cs:L46-92], [src/bflat/CommonOptions.cs:L26-74] and [src/bflat/ILBuildCommand.cs:L38]. The architecture view of the same settings is [arc42 §8.5](../../docs/architecture/arc42.md#85-configuration).

| Setting | Kind | Declared or read at | Effect |
| --- | --- | --- | --- |
| `BFLAT_HOME` | Environment variable | [src/bflat/CommonOptions.cs:L89] | Layout root, read once per process; when unset, `AppContext.BaseDirectory`. Assumption: for the native `bflat` binary that is the directory holding it, which `BuildLayouts` makes the layout root [src/bflat/bflat.csproj:L216] (reason: `AppContext.BaseDirectory` semantics are .NET runtime behaviour outside the repository) |
| `BFLAT_LIB` | Environment variable | [src/bflat/BuildCommand.cs:L355-395] | Replaces the probed library search path and skips its existence check |
| `BFLAT_LD` | Environment variable | [src/bflat/BuildCommand.cs:L806-812] | Linker executable; when unset, `bin/lld` under the layout root |
| `BFLAT_OBJCOPY` | Environment variable | [src/bflat/BuildCommand.cs:L1051-1056] | Symbol tool executable; when unset, `bin/llvm-objcopy` under the layout root |
| `BFLAT_TIMINGS` | Environment variable | [src/bflat/PerfWatch.cs:L25] | Enables the phase timing lines on stdout only when it holds the activation value compared at the cited line; read once per process |
| `OutputType`, `TargetFramework`, `AllowUnsafeBlocks`, `Version`, `SatelliteResourceLanguages` | MSBuild properties (declared) | [src/bflat/bflat.csproj:L4-10] | Project shape; `Version` is the product version, overridable from the command line [.github/workflows/cicd.yml:L39] |
| `RuntimeVersion`, `RuntimeUri`, `BlobsVersion`, `BlobsUri`, `MicrosoftCodeAnalysisCSharpVersion` | MSBuild properties (declared) | [src/bflat/bflat.csproj:L12-20] | Pinned upstream versions and download bases; the two versions also become the `--info` metadata [src/bflat/bflat.csproj:L22-31] |
| `CompilerHost`, `DownloadCachePath` | MSBuild properties (declared) | [src/bflat/bflat.csproj:L39-43] | Host layout selection, defaulted automatically only on `win-x64` and `linux-x64` SDK hosts; download cache location, defaulting to `BaseIntermediateOutputPath` |
| `LayoutOutputPath`, `IntermediateLayoutOutputPath`, `BflatName` | MSBuild properties (declared inside `BuildLayouts`) | [src/bflat/bflat.csproj:L192-197] | Per-host layout folder, per-host intermediate folder, and the compiler file name per host OS |
| `BuildDependsOn` | SDK property (appended) | [src/bflat/bflat.csproj:L254-256] | Adds `CreateCompilerLayout` to every SDK `Build` |
| `OutputPath`, `IntermediateOutputPath` | SDK properties (overridden per host) | [src/bflat/bflat.csproj:L201-207] | Redirect the per-host download and extraction into the layout folders |
| `BaseIntermediateOutputPath`, `NETCoreSdkRuntimeIdentifier`, `RunCommand`, `OS` | SDK properties (consumed) | [src/bflat/bflat.csproj:L40-42], [src/bflat/bflat.csproj:L141-142], [src/bflat/bflat.csproj:L225], [src/bflat/bflat.csproj:L234-248] | Cache default, host-default detection, the SDK-built bflat used for the self-compile and the ZeroLib builds, and the `chmod` condition |
| `MSBuildProjectFullPath`, `MSBuildThisFileDirectory` | MSBuild reserved properties (consumed built-ins) | [src/bflat/bflat.csproj:L201], [src/bflat/bflat.csproj:L235-249], [src/Directory.Build.props:L3] | Re-invoke the project once per host; locate `src/zerolib` as the working directory of the ZeroLib builds; root `layouts/` beside `src/` |
| `LayoutsDirectory` | MSBuild property (declared for all projects) | [src/Directory.Build.props:L3] | Root of `layouts/` |
| `SupportedHost`, `SupportedTarget`, `RuntimeArtifact`, `CompilerBlob`, `SdkBlob`, `Blob`, `BflatArg` | MSBuild items (declared) | [src/bflat/bflat.csproj:L45-96], [src/bflat/bflat.csproj:L209-218] | Host and target matrix, artifact lists, self-compile arguments |
| `Compile`, `RuntimeCopyLocalItems` | SDK items (consumed) | [src/bflat/bflat.csproj:L210], [src/bflat/bflat.csproj:L217] | The project's own sources and the restored runtime assemblies, passed to the self-compile as inputs and `-r` references |
| `CreateCompilerLayout`, `DownloadRuntimeArtifacts`, `DownloadBlobs`, `ExtractHostCompiler`, `ExtractCompilerBlob`, `ExtractRefs`, `ExtractLibraries`, `ExtractSdkBlobs`, `BuildLayouts` | MSBuild targets | [src/bflat/bflat.csproj:L98-250] | Layout bootstrap |

Package restore needs a contributor `nuget.config` in `src/bflat/` that names a GitHub Packages source and the credential keys `Username` and `ClearTextPassword` [BUILDING.md:L7-22]; that file is git-ignored [.gitignore:L6].

## Data flows

Both verbs start in `Program.Main`: a launch through a symbolic link first re-executes the link's final target with the same arguments and returns its exit code [src/bflat/Program.cs:L32-42]; otherwise the parser dispatches to the verb's `Handle` [src/bflat/Program.cs:L81-100], [src/bflat/CommandBase.cs:L21-26].

`build` runs these steps in order [src/bflat/BuildCommand.cs:L146-1069]:

1. Options and inputs are resolved: with no file list every `*.cs` under the current directory is compiled, and references come from the layout [src/bflat/CommonOptions.cs:L91-141]; the target OS and architecture default to the host's and are overridden by `--os` and `--arch` [src/bflat/BuildCommand.cs:L170-205].
2. Roslyn builds the compilation [src/bflat/BuildCommand.cs:L224-235], infers a shared library when there is no entry point and no `--target` [src/bflat/BuildCommand.cs:L237-248], and emits the IL assembly into a `MemoryStream`; on compile errors the diagnostics go to stderr and `Handle` returns 1 [src/bflat/BuildCommand.cs:L250-271].
3. The output path is `-o` as given, or else the first input's name, or the current directory's [src/bflat/CommonOptions.cs:L76-87], with `.exe` or `.dll` on Windows, `.efi` on UEFI, nothing for Linux executables and a `lib` prefix plus `.so` for Linux shared libraries [src/bflat/BuildCommand.cs:L274-300].
4. For a non-DotNet standard library, process-wide `SettingsTunnel` flags are set [src/bflat/BuildCommand.cs:L321-329]; the emitted image is then handed to the type system through an anonymous memory-mapped file, with nothing written to disk [src/bflat/BuildCommand.cs:L342-343], [src/bflat/BflatTypeSystemContext.cs:L29-46].
5. Unless `BFLAT_LIB` is set, the target library directory, `lib/<os>/<arch>` and for Linux its `<libc>` subdirectory, must exist; otherwise its path goes to stderr and `Handle` returns 1 [src/bflat/BuildCommand.cs:L352-395].
6. The IL provider chain and the feature switches are set up [src/bflat/BuildCommand.cs:L414-417], [src/bflat/BuildCommand.cs:L510-571].
7. Only when optimizing, the IL scanner runs [src/bflat/BuildCommand.cs:L622-667].
8. RyuJIT writes the object file beside the output [src/bflat/BuildCommand.cs:L749-768]; with `--mstat`, MSTAT and DGML files are written beside it too [src/bflat/BuildCommand.cs:L651], [src/bflat/BuildCommand.cs:L672], [src/bflat/BuildCommand.cs:L754].
9. Only for shared libraries, the exports file is written [src/bflat/BuildCommand.cs:L770-782].
10. With `-c`, `Handle` returns 0 and keeps the intermediates [src/bflat/BuildCommand.cs:L794-797].
11. Otherwise `lld` runs [src/bflat/BuildCommand.cs:L1036-1038], followed by best-effort deletion of the object and exports files [src/bflat/BuildCommand.cs:L1040-1042].
12. Only after `lld` returns 0, for Linux targets with `--separate-symbols`, three `llvm-objcopy` passes split the debug information into `<output>.dwo` [src/bflat/BuildCommand.cs:L1044-1066].
13. The exit code is returned: `lld`'s, or the first `llvm-objcopy` pass's when the passes ran [src/bflat/BuildCommand.cs:L1059-1060], [src/bflat/BuildCommand.cs:L1068].

`build-il` runs these steps in order [src/bflat/ILBuildCommand.cs:L62-129]:

1. Inputs and references are resolved as for `build`; optimization is off unless `-O` is given [src/bflat/ILBuildCommand.cs:L64-71].
2. Roslyn builds the compilation with `BFLAT` as the only predefined symbol, deterministic only with `--deterministic`, and an output kind from `--target` or else inferred from a static `Main` or global statements, otherwise a library [src/bflat/ILBuildCommand.cs:L79-84], [src/bflat/ILBuildCommand.cs:L176-239].
3. The output file is created and the assembly emitted into it [src/bflat/ILBuildCommand.cs:L102-105].
4. On compile errors the diagnostics go to stderr, the output file is deleted best-effort and `Handle` returns 1 [src/bflat/ILBuildCommand.cs:L107-126]; otherwise it returns 0 [src/bflat/ILBuildCommand.cs:L128].

Phase timing lines and the `-x` command echo go to stdout [src/bflat/PerfWatch.cs:L45], [src/bflat/BuildCommand.cs:L1026-1029]; compile errors go to stderr [src/bflat/BuildCommand.cs:L265-268]. In release builds of bflat an exception escaping the verb prints `Error:` with its message, then the full exception, on stderr and returns 1 [src/bflat/Program.cs:L90-99]. bflat does not capture the output of `lld` or `llvm-objcopy` [src/bflat/BuildCommand.cs:L1024-1034].

## Design patterns

- Pipes and filters: `Handle` passes the sources through the fixed stages listed under Data flows [src/bflat/BuildCommand.cs:L146-1069].
- Builder: `RyuJitCompilationBuilder` and `ILScannerBuilder` assemble the compilation and the scanner [src/bflat/BuildCommand.cs:L484-689].
- Decorator: IL providers wrap one another, from `NativeAotILProvider` through `HardwareIntrinsicILProvider` to `SubstitutedILProvider` [src/bflat/BuildCommand.cs:L216], [src/bflat/BuildCommand.cs:L414-417], [src/bflat/BuildCommand.cs:L569-571].
- Strategy and policy objects: stack-trace, metadata, resource, invoke-thunk and preinitialization policies are chosen from the options [src/bflat/BuildCommand.cs:L573-631], and the P/Invoke policy decides direct binding [src/bflat/BuildCommand.cs:L508].
- Template method: each verb implements `Handle` behind the shared `CommandBase` adapter [src/bflat/CommandBase.cs:L21-26].
- Convention over configuration: the toolchain is found at fixed relative paths under `HomePath`, `ref/`, `lib/` and `bin/`, unless an environment variable overrides them [src/bflat/CommonOptions.cs:L89], [src/bflat/CommonOptions.cs:L105], [src/bflat/BuildCommand.cs:L360], [src/bflat/BuildCommand.cs:L811].
- Self-hosting: `BuildLayouts` compiles bflat's own sources with the SDK-built bflat for every host [src/bflat/bflat.csproj:L209-225].

## Known limitations

- [TS-1](../../docs/architecture/arc42.md#ts-1): the exit codes of `llvm-objcopy` passes 2 and 3 are discarded, so a failed strip or debuglink still returns 0 [src/bflat/BuildCommand.cs:L1059-1064].
- [TS-2](../../docs/architecture/arc42.md#ts-2): there is no timeout on child processes; `lld`, `llvm-objcopy` and the launcher re-exec are awaited with no timeout [src/bflat/BuildCommand.cs:L1031-1032], [src/bflat/Program.cs:L38-39].
- [TS-3](../../docs/architecture/arc42.md#ts-3): `--feature Name=False` enables the feature, because any value other than lowercase `false` means true [src/bflat/BuildCommand.cs:L562].
- [TS-4](../../docs/architecture/arc42.md#ts-4): `--libc` is not validated; it becomes a path component on Linux and is compared only with `none` on Windows [src/bflat/BuildCommand.cs:L352], [src/bflat/BuildCommand.cs:L386], [src/bflat/BuildCommand.cs:L887].
- [TS-5](../../docs/architecture/arc42.md#ts-5): the outer `BuildLayouts` semaphore is declared as the target's output but never created [src/bflat/bflat.csproj:L185-188], [src/bflat/bflat.csproj:L189-249], so MSBuild never skips the target as up to date on it; its unconditional self-compile [src/bflat/bflat.csproj:L225] and ZeroLib builds [src/bflat/bflat.csproj:L234-249] run whenever it runs, while the downloads stay skipped while the versioned ZIP exists [src/bflat/bflat.csproj:L103], [src/bflat/bflat.csproj:L114] and the extractions keep their own semaphores [src/bflat/bflat.csproj:L123-183].
- [TS-6](../../docs/architecture/arc42.md#ts-6): documentation and code differ in two places. (a) `README.md` says `DEBUG` is defined when not optimizing [README.md:L113], but bflat adds only `BFLAT` and the architecture and OS symbols [src/bflat/ILBuildCommand.cs:L142-157], [src/bflat/ILBuildCommand.cs:L184-187]; a user can still pass `-d DEBUG` [src/bflat/CommonOptions.cs:L52-54]. (b) `samples/DynamicLibrary/README.md` says `library.so` [samples/DynamicLibrary/README.md:L11], but without `-o` the default Linux shared-library name is `liblibrary.so` [src/bflat/BuildCommand.cs:L274-298].

Further rows for this module, TS-7 to TS-11, TS-19, TS-20, TS-22, TS-28, TS-30 and TS-31, are in [arc42 chapter 11](../../docs/architecture/arc42.md#11-risks-and-technical-debt).
