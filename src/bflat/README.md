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
| `BflatTypeSystemContext.cs` | Type-system bridge | In-memory PE and, when embedded, its PDB registered as the compiled module [src/bflat/BflatTypeSystemContext.cs:L29-46]: the bridge always registers the PE-backed module and passes it a symbol reader only when `TryOpenEmbedded` finds a portable PDB embedded in the PE [src/bflat/BflatTypeSystemContext.cs:L41-45], which `build` emits unless `--no-debug-info` is given [src/bflat/BuildCommand.cs:L250-257] |
| `ConfigurablePInvokePolicy.cs` | Interop policy | Direct versus lazy P/Invoke [src/bflat/ConfigurablePInvokePolicy.cs:L19-79], [src/bflat/ConfigurablePInvokePolicy.cs:L142-171] |
| `InstructionSetHelpers.cs` | ISA configurator | Target-architecture parsing and `-m` instruction-set configuration, including `native` [src/bflat/InstructionSetHelpers.cs:L20-315] |
| `PerfWatch.cs` | Phase timer (no building block of its own) | Times a named phase and prints its duration only when timing is enabled [src/bflat/PerfWatch.cs:L20-50] |
| `bflat.csproj` | Layout builder | Download, extraction, self-hosting and ZeroLib builds [src/bflat/bflat.csproj:L98-256] |

`ConfigurablePInvokePolicy.cs` and `InstructionSetHelpers.cs` carry the .NET Foundation MIT header [src/bflat/ConfigurablePInvokePolicy.cs:L1-2], [src/bflat/InstructionSetHelpers.cs:L1-2]; the other seven source files carry the AGPL header in lines 1 to 15 [src/bflat/Program.cs:L1-15], [src/bflat/CommandBase.cs:L1-15], [src/bflat/CommonOptions.cs:L1-15], [src/bflat/ILBuildCommand.cs:L1-15], [src/bflat/BuildCommand.cs:L1-15], [src/bflat/BflatTypeSystemContext.cs:L1-15], [src/bflat/PerfWatch.cs:L1-15].

## Place in the architecture

The files map onto nine building blocks of [arc42 chapter 5](../../docs/architecture/arc42.md#5-building-block-view): `Program.cs` and `CommandBase.cs` form the CLI host [src/bflat/Program.cs:L46-85], [src/bflat/CommandBase.cs:L21-26], `CommonOptions.cs` the option catalogue [src/bflat/CommonOptions.cs:L26-74], `ILBuildCommand.cs` the C# front end [src/bflat/ILBuildCommand.cs:L131-247], `BflatTypeSystemContext.cs` the type-system bridge [src/bflat/BflatTypeSystemContext.cs:L29-46], `ConfigurablePInvokePolicy.cs` the interop policy [src/bflat/ConfigurablePInvokePolicy.cs:L19-79] and `InstructionSetHelpers.cs` the ISA configurator [src/bflat/InstructionSetHelpers.cs:L20-315]; `BuildCommand.cs` holds both the native compilation engine [src/bflat/BuildCommand.cs:L333-797] and the link and symbol stage [src/bflat/BuildCommand.cs:L800-1066]; `bflat.csproj` is the layout builder [src/bflat/bflat.csproj:L98-256]. By default the compiler finds its run-time files and tools in the layout rooted at `HomePath` [src/bflat/CommonOptions.cs:L89], each through its own lookup that Dependencies lists: the `ref/` reference assemblies, or ZeroLib's `ref/zerolib.dll` alone for `--stdlib:zero`, are added to the `-r` files unless `--stdlib:none` [src/bflat/CommonOptions.cs:L99-120]; the target libraries come from the layout's `lib/` tree unless `BFLAT_LIB` replaces that search path [src/bflat/BuildCommand.cs:L352-406]; `lld` and `llvm-objcopy` come from its `bin/` unless `BFLAT_LD` or `BFLAT_OBJCOPY` names them [src/bflat/BuildCommand.cs:L806-812], [src/bflat/BuildCommand.cs:L1051-1056]; only `jitinterface_<arch>` is loaded with `DllImportSearchPath.ApplicationDirectory` instead [src/bflat/InstructionSetHelpers.cs:L88-89]. Two modules consume the built layouts, each through its own interface: the [test harness](../bflat.Tests/README.md) finds `layouts/<os>-<arch>/bflat`, `bflat.exe` on Windows hosts, by walking up from its assembly's directory [src/bflat.Tests/BflatCompilation.cs:L65-86] and runs it as a child process [src/bflat.Tests/BflatCompilation.cs:L26-47], and CI runs [debloat](../debloat/README.md) on the `lib` directory of each of the four layouts after `BuildLayouts` [.github/workflows/cicd.yml:L34-45], [src/debloat/Program.cs:L24-29]. No project in `src` declares a `ProjectReference` [`git grep -n ProjectReference 5c2a614 -- src`: no match], and the shared `layouts/` folder is rooted by `LayoutsDirectory` [src/Directory.Build.props:L3].

Proposal: in the proposed bflat build service on AKS, this compiler runs unchanged as the main container's entry process in each Pod attempt of the compile Job that the submission service creates per accepted request, one intended invocation rather than an exactly-once guarantee (R-32); see [arc42 §5.4](../../docs/architecture/arc42.md#54-target-building-blocks-proposal).

## Dependencies

Package references, all prerelease versions:

- `BFlat.Compiler` 10.0.0-rc.1.25527.1 [src/bflat/bflat.csproj:L13], [src/bflat/bflat.csproj:L34], a package built out of the `bflattened/runtime` repository [BUILDING.md:L5].
- `Microsoft.CodeAnalysis.CSharp` 5.0.0-2.final, the Roslyn C# compiler [src/bflat/bflat.csproj:L19], [src/bflat/bflat.csproj:L35].
- `System.CommandLine` 2.0.0-beta4.22272.1, the command-line parser [src/bflat/bflat.csproj:L36].

Run-time files and tools, each found by its own lookup; the layout paths below are defaults under `HomePath`, which is `BFLAT_HOME` or else `AppContext.BaseDirectory` [src/bflat/CommonOptions.cs:L89]:

- Reference assemblies for both verbs [src/bflat/BuildCommand.cs:L168], [src/bflat/ILBuildCommand.cs:L67-69]: the `-r` files always [src/bflat/CommonOptions.cs:L26-31], plus, unless `--stdlib:none`, the layout's `ref/zerolib.dll` for `--stdlib:zero` or every `ref/*.dll` except those whose file names end in `zerolib.dll` [src/bflat/CommonOptions.cs:L112-116] for the default .NET library [src/bflat/CommonOptions.cs:L99-120].
- Target libraries: by default the search path lists, most specific first, `lib/<os>/<arch>/<libc>` for Linux targets only (`glibc` when `--libc` is omitted), `lib/<os>/<arch>`, `lib/<os>` and `lib`, and its first entry must exist; `BFLAT_LIB` replaces the whole path and skips that check [src/bflat/BuildCommand.cs:L352-395]. The path goes to `lld` as library search paths [src/bflat/BuildCommand.cs:L827-830], [src/bflat/BuildCommand.cs:L904-909], and, unless `--stdlib:none`, its `*.dll` files, or only `zerolib.dll` for `--stdlib:zero`, become ILCompiler references, replacing any `-r` or `ref/` reference of the same file name without extension [src/bflat/BuildCommand.cs:L345-350], [src/bflat/BuildCommand.cs:L397-406].
- Tools: `bin/lld`, the linker, unless `BFLAT_LD` names another [src/bflat/BuildCommand.cs:L806-812], and `bin/llvm-objcopy`, the symbol tool, unless `BFLAT_OBJCOPY` names another [src/bflat/BuildCommand.cs:L1051-1056]; both default names get `.exe` when bflat runs on a Windows host, whatever the target [src/bflat/BuildCommand.cs:L809-811], [src/bflat/BuildCommand.cs:L1054-1055], and both defaults are extracted from the `compiler-<host>` archive [src/bflat/bflat.csproj:L134-146].
- The native library `jitinterface_<arch>`, where `<arch>` is the compiler process's architecture, loaded only for `-m native` and with `DllImportSearchPath.ApplicationDirectory`, not from `HomePath` [src/bflat/InstructionSetHelpers.cs:L78-96]. Assumption: it ships in the `bflat-compiler-native-<host>` archive that is extracted to the layout root [src/bflat/bflat.csproj:L123-132] (reason: the archive contents are not in the repository).
- `WindowsAPIs.txt` at the `HomePath` root, read for Windows targets [src/bflat/BuildCommand.cs:L490-492].

The compiler has no networking code [`git grep -n -E "using System\.Net|HttpClient|WebClient|TcpClient|new Socket" 5c2a614 -- "src/bflat/*.cs"`: no match]; it works on local files and child processes only.

Build-time inputs come from two separate sources. `BFlat.Compiler` is restored from the GitHub Packages feed [src/bflat/bflat.csproj:L34], [BUILDING.md:L13], which requires an authenticated account even for reads [BUILDING.md:L5]. The pinned release ZIPs, 21 distinct archives across the four hosts [src/bflat/bflat.csproj:L85-96], [src/bflat/bflat.csproj:L201-207], are downloaded from the GitHub Releases of `bflattened/runtime` and `bflattened/blobs` [src/bflat/bflat.csproj:L14], [src/bflat/bflat.csproj:L17] by the `DownloadRuntimeArtifacts` and `DownloadBlobs` targets, only when the versioned ZIP is absent from the download cache [src/bflat/bflat.csproj:L101-121]. The .NET SDK is a bootstrap-only dependency [BUILDING.md:L3].

## Main use cases

Each command below is supported by the cited verb, option and file declarations; none was run for this documentation. The `build` options are declared at [src/bflat/BuildCommand.cs:L46-132], the `build-il` options at [src/bflat/ILBuildCommand.cs:L38-60] and the shared ones at [src/bflat/CommonOptions.cs:L26-74]. Input file names are used as given, relative to the current directory, and no other folder is searched [src/bflat/CommonOptions.cs:L91-97], [src/bflat/ILBuildCommand.cs:L199-208], so each example that reads sources names the folder it runs in.

A native executable comes from one source file [README.md:L8-10], [samples/HelloWorld/README.md:L7-9]; with no file list, every `*.cs` under the current directory is compiled instead [src/bflat/CommonOptions.cs:L91-97]. The command runs in `samples/HelloWorld/`, which holds `hello.cs` [samples/HelloWorld/hello.cs]:

```console
$ bflat build hello.cs
```

A shared library is produced when the sources have no entry point and `--target` is not given [src/bflat/BuildCommand.cs:L237-248], [samples/DynamicLibrary/README.md:L5-9]. The command runs in `samples/DynamicLibrary/`, which holds `library.cs` [samples/DynamicLibrary/library.cs]:

```console
$ bflat build library.cs
```

Cross-compilation selects the target with `--os`, `--arch` and `--libc` [src/bflat/BuildCommand.cs:L68-81], and `--os` and `--arch` are parsed at [src/bflat/BuildCommand.cs:L184-205]; the first line is the README example [README.md:L12], and the second targets the `linux-bionic-arm64` layout libraries [src/bflat/bflat.csproj:L80-82], [README.md:L26]. Both run in `samples/HelloWorld/`, which holds `hello.cs` [samples/HelloWorld/hello.cs]:

```console
$ bflat build hello.cs --os:windows
$ bflat build hello.cs --os:linux --arch:arm64 --libc:bionic
```

A size-optimised build turns off reflection, stack-trace data, globalization and exception messages [src/bflat/BuildCommand.cs:L46-49], [README.md:L60-107], and `-Os` [src/bflat/BuildCommand.cs:L64] favours code size [src/bflat/BuildCommand.cs:L153-158]. `--no-pie` [src/bflat/BuildCommand.cs:L50] and `--separate-symbols` [src/bflat/BuildCommand.cs:L57] act only on some targets, and the target defaults to the host OS and the compiler process architecture [src/bflat/BuildCommand.cs:L170-182]. `--no-pie` adds `/fixed` only for Windows executables (`Exe`, `WinExe`) whose architecture is not Arm64 [src/bflat/BuildCommand.cs:L818], [src/bflat/BuildCommand.cs:L843-851] and drops the `-pie` flag Linux executables otherwise get [src/bflat/BuildCommand.cs:L899], [src/bflat/BuildCommand.cs:L970-977]; shared libraries and UEFI images are unaffected [src/bflat/BuildCommand.cs:L839-842], [src/bflat/BuildCommand.cs:L853-859], [src/bflat/BuildCommand.cs:L960-969]. `--separate-symbols` splits the debug information into a `.dwo` file only for Linux targets and only after `lld` returns 0 [src/bflat/BuildCommand.cs:L1044-1066]. The `build` verb registers each of these options [src/bflat/BuildCommand.cs:L93-132]. The command is the MinimalSize sample's own [samples/MinimalSize/README.md:L5-7] and runs in `samples/MinimalSize/`, which holds `minimalsize.cs` [samples/MinimalSize/minimalsize.cs]:

```console
$ bflat build minimalsize.cs --no-reflection --no-stacktrace-data --no-globalization --no-exception-messages -Os --no-pie --separate-symbols
```

ZeroLib replaces the .NET standard library with `--stdlib:zero` [src/bflat/CommonOptions.cs:L37-39], [samples/Snake/README.md:L13-15], and UEFI is supported only with ZeroLib [README.md:L28]. The commands run in the Snake sample's folder, `samples/Snake/`: the first builds the sample with ZeroLib [samples/Snake/README.md:L9-15], and the last two are the sample's UEFI boot application commands [samples/Snake/README.md:L25-30], unchanged except for `--arch:x64` on the `bflat build` line, because without `--arch` the target architecture is the compiler process's, for example Arm64 in an Arm64 process [src/bflat/BuildCommand.cs:L178-193], so the added option keeps the image x64, as its `bootx64.efi` name says, on every host. `--os` [src/bflat/BuildCommand.cs:L72-75] and `--arch` [src/bflat/BuildCommand.cs:L68-71] select the target operating system and architecture, `-o` [src/bflat/CommonOptions.cs:L45-50] sets the output file path, and the `build` verb registers these options and `--stdlib` [src/bflat/BuildCommand.cs:L93-132]. The default library lookup requires `lib/uefi/x64` for this target [src/bflat/BuildCommand.cs:L360-394], and `BuildLayouts` creates that layout directory and builds its ZeroLib [src/bflat/bflat.csproj:L227-228], [src/bflat/bflat.csproj:L244]:

```console
$ bflat build --stdlib:zero
$ mkdir -p efi/boot
$ bflat build --stdlib:zero --os:uefi --arch:x64 -o:efi/boot/bootx64.efi
```

`build-il` stops after Roslyn and writes an IL assembly [src/bflat/ILBuildCommand.cs:L62-129]; `-O` compiles with `OptimizationLevel.Release` instead of `OptimizationLevel.Debug` [src/bflat/ILBuildCommand.cs:L38], [src/bflat/ILBuildCommand.cs:L71]. With `-o`, the assembly is written to that file exactly as given [src/bflat/ILBuildCommand.cs:L89], [src/bflat/ILBuildCommand.cs:L102-105]. Without it, the file is named after the first input, or else the current directory, and placed in the current directory [src/bflat/ILBuildCommand.cs:L73-76], [src/bflat/CommonOptions.cs:L76-87]; its suffix follows an explicit `--target`, `.dll` for `Shared` and `.exe` for `Exe` and `WinExe`, and only when `--target` is omitted is it `.exe` when Roslyn finds an entry point and `.dll` otherwise [src/bflat/ILBuildCommand.cs:L89-97]. The command runs in `samples/HelloWorld/`, which holds `hello.cs` [samples/HelloWorld/hello.cs]:

```console
$ bflat build-il hello.cs -O
```

`--info` prints the .NET runtime and C# compiler versions recorded in the assembly metadata [src/bflat/Program.cs:L53-74], [src/bflat/bflat.csproj:L22-31], and `-v` prints the version [src/bflat/Program.cs:L82]:

```console
$ bflat --info
$ bflat -v
```

The layouts are built from source with the `BuildLayouts` target [src/bflat/bflat.csproj:L185-250], [BUILDING.md:L43], which first needs the authenticated package restore [BUILDING.md:L5-24] and writes one layout per host under `layouts/` at the repository root, whatever the working directory [src/Directory.Build.props:L3], [BUILDING.md:L46]. `BuildLayouts` depends on the SDK `Build` target [src/bflat/bflat.csproj:L185-188], which also runs `CreateCompilerLayout` [src/bflat/bflat.csproj:L254-256] and so extracts the host compiler archives named after `CompilerHost` [src/bflat/bflat.csproj:L85-96], [src/bflat/bflat.csproj:L123-146]; only after that does the per-host loop pass its own `CompilerHost` for each layout [src/bflat/bflat.csproj:L201-207]. `CompilerHost` is defaulted only when the SDK runtime identifier, `NETCoreSdkRuntimeIdentifier`, is that of Windows x64 or Linux x64 [src/bflat/bflat.csproj:L39-41], so the bare command below infers its host layout only on those two SDK hosts; on any other SDK host, `CompilerHost` must be supplied explicitly as the `SupportedHost` entry that matches that host [src/bflat/bflat.csproj:L45-62]. The command runs from the repository root, where its project path resolves, as the `BUILDING.md` commands do [BUILDING.md:L26-32]:

```console
$ dotnet build src/bflat/bflat.csproj -t:BuildLayouts
```

The samples show these uses end to end: [HelloWorld](../../samples/HelloWorld/README.md), [DynamicLibrary](../../samples/DynamicLibrary/README.md), [MinimalSize](../../samples/MinimalSize/README.md), [Snake](../../samples/Snake/README.md) and [Sokol](../../samples/Sokol/README.md).

## Configuration

The table names each setting with its kind, where it is declared or read, and its effect; it never gives a value. Command-line options are not repeated here; they are declared at [src/bflat/BuildCommand.cs:L46-92], [src/bflat/CommonOptions.cs:L26-74] and [src/bflat/ILBuildCommand.cs:L38-60]. The architecture view of the same settings is [arc42 §8.5](../../docs/architecture/arc42.md#85-configuration).

| Setting | Kind | Declared or read at | Effect |
| --- | --- | --- | --- |
| `BFLAT_HOME` | Environment variable | [src/bflat/CommonOptions.cs:L89] | Layout root, read once per process; when unset, `AppContext.BaseDirectory`. Assumption: for the native `bflat` binary that is the directory holding it, which `BuildLayouts` makes the layout root [src/bflat/bflat.csproj:L216] (reason: `AppContext.BaseDirectory` semantics are .NET runtime behaviour outside the repository) |
| `BFLAT_LIB` | Environment variable | [src/bflat/BuildCommand.cs:L355-395] | Replaces the probed library search path and skips its existence check |
| `BFLAT_LD` | Environment variable | [src/bflat/BuildCommand.cs:L806-812] | Linker executable; when unset, `bin/lld` under the layout root, `bin/lld.exe` when bflat runs on a Windows host [src/bflat/BuildCommand.cs:L809-811] |
| `BFLAT_OBJCOPY` | Environment variable | [src/bflat/BuildCommand.cs:L1051-1056] | Symbol tool executable; when unset, `bin/llvm-objcopy` under the layout root, `bin/llvm-objcopy.exe` when bflat runs on a Windows host [src/bflat/BuildCommand.cs:L1054-1055] |
| `BFLAT_TIMINGS` | Environment variable | [src/bflat/PerfWatch.cs:L25] | Enables the phase timing lines only when it holds the activation value compared at [src/bflat/PerfWatch.cs:L25], which reads it once per process; each line is written to stdout when its phase completes [src/bflat/PerfWatch.cs:L41-49] |
| `OutputType`, `TargetFramework`, `AllowUnsafeBlocks`, `Version`, `SatelliteResourceLanguages` | MSBuild properties (declared) | [src/bflat/bflat.csproj:L4-10] | Project shape; `Version` is the product version, overridable from the command line [.github/workflows/cicd.yml:L39] |
| `RuntimeVersion`, `RuntimeUri`, `BlobsVersion`, `BlobsUri`, `MicrosoftCodeAnalysisCSharpVersion` | MSBuild properties (declared) | [src/bflat/bflat.csproj:L12-20] | Pinned upstream versions and download bases. `RuntimeVersion` and `MicrosoftCodeAnalysisCSharpVersion` become the assembly metadata that `--info` prints [src/bflat/bflat.csproj:L22-31], [src/bflat/Program.cs:L55-73] and version the `BFlat.Compiler` and `Microsoft.CodeAnalysis.CSharp` packages [src/bflat/bflat.csproj:L34-35]; `RuntimeVersion` also selects the runtime ZIPs [src/bflat/bflat.csproj:L101-110], and `BlobsVersion` selects the blob ZIPs [src/bflat/bflat.csproj:L112-120] |
| `CompilerHost`, `DownloadCachePath` | MSBuild properties (declared) | [src/bflat/bflat.csproj:L39-43] | Host layout selection, defaulted automatically only on Windows x64 and Linux x64 SDK hosts, detected from `NETCoreSdkRuntimeIdentifier` [src/bflat/bflat.csproj:L39-43]; download cache location, defaulting to `BaseIntermediateOutputPath` |
| `LayoutOutputPath`, `IntermediateLayoutOutputPath`, `BflatName` | MSBuild properties (declared inside `BuildLayouts`) | [src/bflat/bflat.csproj:L192-197] | Per-host layout folder, per-host intermediate folder, and the compiler file name per host OS |
| `BuildDependsOn` | SDK property (appended) | [src/bflat/bflat.csproj:L254-256] | Adds `CreateCompilerLayout` to every SDK `Build` |
| `OutputPath`, `IntermediateOutputPath` | SDK properties (overridden per host) | [src/bflat/bflat.csproj:L201-207] | Set per host to `LayoutOutputPath` and `IntermediateLayoutOutputPath` [src/bflat/bflat.csproj:L201-207]. `OutputPath` is the folder under which the extract targets unzip [src/bflat/bflat.csproj:L127-128], [src/bflat/bflat.csproj:L138-139], [src/bflat/bflat.csproj:L152-153], [src/bflat/bflat.csproj:L163-164], [src/bflat/bflat.csproj:L178-179], and `IntermediateOutputPath` holds their extraction semaphores [src/bflat/bflat.csproj:L123-183]. Neither moves the downloads: the ZIPs go to `DownloadCachePath` [src/bflat/bflat.csproj:L101-121], which the per-host call passes on unchanged [src/bflat/bflat.csproj:L201-207] |
| `BaseIntermediateOutputPath`, `NETCoreSdkRuntimeIdentifier`, `RunCommand`, `OS` | SDK properties (consumed) | [src/bflat/bflat.csproj:L40-42], [src/bflat/bflat.csproj:L141-142], [src/bflat/bflat.csproj:L225], [src/bflat/bflat.csproj:L234-248] | Cache default, host-default detection, the SDK-built bflat used for the self-compile and the ZeroLib builds, and the `chmod` condition |
| `MSBuildProjectFullPath`, `MSBuildThisFileDirectory` | MSBuild reserved properties (consumed built-ins) | [src/bflat/bflat.csproj:L201], [src/bflat/bflat.csproj:L235-249], [src/Directory.Build.props:L3] | Re-invoke the project once per host; locate `src/zerolib` as the working directory of the ZeroLib builds; root `layouts/` beside `src/` |
| `LayoutsDirectory` | MSBuild property (declared for all projects) | [src/Directory.Build.props:L3] | Root of `layouts/` |
| `SupportedHost`, `SupportedTarget`, `RuntimeArtifact`, `CompilerBlob`, `SdkBlob`, `Blob`, `BflatArg` | MSBuild items (declared) | [src/bflat/bflat.csproj:L45-96], [src/bflat/bflat.csproj:L209-218] | Host and target matrix, artifact lists, self-compile arguments |
| `Compile`, `RuntimeCopyLocalItems` | SDK items (consumed) | [src/bflat/bflat.csproj:L210], [src/bflat/bflat.csproj:L217] | The project's own sources and the restored runtime assemblies, passed to the self-compile as inputs and `-r` references |
| `CreateCompilerLayout`, `DownloadRuntimeArtifacts`, `DownloadBlobs`, `ExtractHostCompiler`, `ExtractCompilerBlob`, `ExtractRefs`, `ExtractLibraries`, `ExtractSdkBlobs`, `BuildLayouts` | MSBuild targets | [src/bflat/bflat.csproj:L98-250] | Layout bootstrap |

Package restore needs an authenticated GitHub Packages source for `BFlat.Compiler` [BUILDING.md:L5], [src/bflat/bflat.csproj:L34]. `BUILDING.md` documents one local setup: a contributor `nuget.config` in `src/bflat/` that names that source and the credential keys `Username` and `ClearTextPassword` [BUILDING.md:L7-22], a file that is git-ignored [.gitignore:L6]. CI registers the source with `dotnet nuget add source`, run from `src/bflat` [.github/workflows/cicd.yml:L30-33].

## Data flows

Both verbs start in `Program.Main`: a launch through a symbolic link first re-executes the link's final target with the same arguments and returns its exit code [src/bflat/Program.cs:L32-42]; otherwise the parser dispatches to the verb's `Handle` [src/bflat/Program.cs:L81-100], [src/bflat/CommandBase.cs:L21-26].

`build` runs these steps in order [src/bflat/BuildCommand.cs:L146-1069]:

1. Options and inputs are resolved: with no file list every `*.cs` under the current directory is compiled [src/bflat/CommonOptions.cs:L91-97], and the references are the `-r` files plus, unless `--stdlib:none`, the layout's `ref/` assemblies [src/bflat/BuildCommand.cs:L168], [src/bflat/CommonOptions.cs:L99-120]; the target OS defaults to the host OS and the architecture to the compiler process's architecture [src/bflat/BuildCommand.cs:L170-182], and `--os` and `--arch` override them [src/bflat/BuildCommand.cs:L184-205].
2. Roslyn builds the compilation [src/bflat/BuildCommand.cs:L224-235], whose managed output kind bflat chooses as for `build-il` below [src/bflat/ILBuildCommand.cs:L176-182], [src/bflat/ILBuildCommand.cs:L212-246]. bflat then selects the native target itself: with `--target`, a shared library only for `Shared`; without it, bflat asks Roslyn for the compilation's entry point and selects a shared library when there is none and an executable otherwise [src/bflat/BuildCommand.cs:L237-248]. Roslyn then emits the IL assembly into a `MemoryStream`; on compile errors the error diagnostics go to stderr and `Handle` returns 1 [src/bflat/BuildCommand.cs:L250-271].
3. The output path is `-o` as given, or else the first input's name, or the current directory's [src/bflat/CommonOptions.cs:L76-87], with `.exe` or `.dll` on Windows, `.efi` on UEFI, nothing for Linux executables and a `lib` prefix plus `.so` for Linux shared libraries [src/bflat/BuildCommand.cs:L274-300].
4. For a non-DotNet standard library, process-wide `SettingsTunnel` flags are set [src/bflat/BuildCommand.cs:L321-329]; the emitted image is then handed to the type system through an anonymous memory-mapped file, with nothing written to disk [src/bflat/BuildCommand.cs:L342-343], [src/bflat/BflatTypeSystemContext.cs:L29-46].
5. Unless `BFLAT_LIB` is set, the target library directory, `lib/<os>/<arch>` and for Linux its `<libc>` subdirectory, must exist; otherwise its path goes to stderr and `Handle` returns 1 [src/bflat/BuildCommand.cs:L352-395].
6. The IL provider chain and the feature switches are set up [src/bflat/BuildCommand.cs:L414-417], [src/bflat/BuildCommand.cs:L510-571].
7. Only when optimizing, the IL scanner runs [src/bflat/BuildCommand.cs:L622-667]; with `--mstat` it also tracks dependencies, and after the scan its dependency log is written to the output path with the extension `.scan.dgml.xml`, so an unoptimized build writes no scan log [src/bflat/BuildCommand.cs:L640], [src/bflat/BuildCommand.cs:L651-653], [src/bflat/BuildCommand.cs:L661-662].
8. RyuJIT writes the object file beside the output [src/bflat/BuildCommand.cs:L749-768]; with `--mstat`, an `MstatObjectDumper` for the MSTAT file, the output path with the extension `.mstat`, is passed to this compilation [src/bflat/BuildCommand.cs:L754], [src/bflat/BuildCommand.cs:L761-762], [src/bflat/BuildCommand.cs:L767].
9. Only for shared libraries, the exports file is written [src/bflat/BuildCommand.cs:L770-782].
10. With `--mstat`, the codegen dependency log, tracked during native compilation, is written after the optional exports file to the output path with the extension `.codegen.dgml.xml` [src/bflat/BuildCommand.cs:L672-674], [src/bflat/BuildCommand.cs:L686], [src/bflat/BuildCommand.cs:L786-787].
11. With `-c`, `Handle` returns 0 and keeps the intermediates [src/bflat/BuildCommand.cs:L794-797].
12. Otherwise `lld` runs [src/bflat/BuildCommand.cs:L1036-1038], followed by best-effort deletion of the object and exports files [src/bflat/BuildCommand.cs:L1040-1042].
13. Only after `lld` returns 0, for Linux targets with `--separate-symbols`, `llvm-objcopy` runs [src/bflat/BuildCommand.cs:L1044-1046]. The first pass, `--only-keep-debug`, writes `<output>.dwo` from the output, and a non-zero status from it is returned at once [src/bflat/BuildCommand.cs:L1059-1060]. Only when it returns 0 do the second pass, `--strip-debug --strip-unneeded` on the output, and the third, `--add-gnu-debuglink` linking the output to `<output>.dwo`, run; their statuses are discarded, see [TS-1](../../docs/architecture/arc42.md#ts-1) [src/bflat/BuildCommand.cs:L1061-1064].
14. `Handle` returns `lld`'s code when `llvm-objcopy` does not run, the first pass's code when that pass fails, and otherwise 0, whatever the second and third passes return [src/bflat/BuildCommand.cs:L1037], [src/bflat/BuildCommand.cs:L1059-1064], [src/bflat/BuildCommand.cs:L1068].

`build-il` runs these steps in order [src/bflat/ILBuildCommand.cs:L62-129]:

1. Inputs and references are resolved as for `build`; optimization is off unless `-O` is given [src/bflat/ILBuildCommand.cs:L64-71].
2. bflat chooses the output kind itself: an explicit `--target` maps to it [src/bflat/ILBuildCommand.cs:L176-182]; otherwise bflat scans the parsed syntax trees and picks a console application when they hold global statements or a method named `Main` with zero or one parameter and a `static` token anywhere in its declaration [src/bflat/ILBuildCommand.cs:L212-236], and a library when they hold neither [src/bflat/ILBuildCommand.cs:L238-239]. Roslyn then builds the compilation with that output kind, `BFLAT` as the only predefined symbol and determinism only with `--deterministic` [src/bflat/ILBuildCommand.cs:L79-84], [src/bflat/ILBuildCommand.cs:L184-187], [src/bflat/ILBuildCommand.cs:L241-246].
3. The output file is created and the assembly emitted into it [src/bflat/ILBuildCommand.cs:L102-105].
4. On compile errors the diagnostics go to stderr, the output file is deleted best-effort and `Handle` returns 1 [src/bflat/ILBuildCommand.cs:L107-126]; otherwise it returns 0 [src/bflat/ILBuildCommand.cs:L128].

Phase timing lines and the `-x` command echo go to stdout [src/bflat/PerfWatch.cs:L45], [src/bflat/BuildCommand.cs:L1026-1029]; compile errors go to stderr [src/bflat/BuildCommand.cs:L265-268]. In release builds of bflat an exception escaping the verb prints `Error:` with its message, then the full exception, on stderr and returns 1 [src/bflat/Program.cs:L90-99]. bflat does not capture the output of `lld` or `llvm-objcopy` [src/bflat/BuildCommand.cs:L1024-1034].

## Design patterns

- Pipes and filters: `Handle` passes the sources through the fixed stages listed under Data flows [src/bflat/BuildCommand.cs:L146-1069].
- Builder: `RyuJitCompilationBuilder` and `ILScannerBuilder` assemble the compilation and the scanner [src/bflat/BuildCommand.cs:L484-689].
- Decorator: IL providers wrap one another, from `NativeAotILProvider` through `HardwareIntrinsicILProvider` to `SubstitutedILProvider` [src/bflat/BuildCommand.cs:L216], [src/bflat/BuildCommand.cs:L414-417], [src/bflat/BuildCommand.cs:L569-571].
- Strategy and policy objects: the stack-trace emission policy follows whether stack-trace data is kept [src/bflat/BuildCommand.cs:L573-574], the metadata and manifest-resource blocking policies follow whether reflection is supported [src/bflat/BuildCommand.cs:L576-591] and the preinitialization policy follows the optimization mode [src/bflat/BuildCommand.cs:L622-631], while the invoke-thunk policy is always `DefaultDynamicInvokeThunkGenerationPolicy` [src/bflat/BuildCommand.cs:L592]; the P/Invoke policy decides direct binding [src/bflat/BuildCommand.cs:L508].
- Template method: each verb implements `Handle` behind the shared `CommandBase` adapter [src/bflat/CommandBase.cs:L21-26].
- Convention over configuration: the layout paths are defaults, `ref/` [src/bflat/CommonOptions.cs:L105], `lib/` [src/bflat/BuildCommand.cs:L360] and `bin/` [src/bflat/BuildCommand.cs:L811], [src/bflat/BuildCommand.cs:L1055] at fixed relative paths under `HomePath`, which `BFLAT_HOME` overrides [src/bflat/CommonOptions.cs:L89]; `-r` adds references [src/bflat/CommonOptions.cs:L101-104], `BFLAT_LIB` replaces the library search path [src/bflat/BuildCommand.cs:L355-356], and `BFLAT_LD` and `BFLAT_OBJCOPY` replace the tool paths [src/bflat/BuildCommand.cs:L806-807], [src/bflat/BuildCommand.cs:L1051-1052]; `jitinterface_<arch>` is the exception, loaded with `DllImportSearchPath.ApplicationDirectory` rather than from `HomePath` [src/bflat/InstructionSetHelpers.cs:L89].
- Self-hosting: `BuildLayouts` compiles bflat's own sources with the SDK-built bflat for every host [src/bflat/bflat.csproj:L209-225].

## Known limitations

- [TS-1](../../docs/architecture/arc42.md#ts-1): the exit codes of `llvm-objcopy` passes 2 and 3 are discarded, so a failed strip or debuglink still returns 0 [src/bflat/BuildCommand.cs:L1059-1064].
- [TS-2](../../docs/architecture/arc42.md#ts-2): there is no timeout on child processes; `lld`, `llvm-objcopy` and the launcher re-exec are awaited with no timeout [src/bflat/BuildCommand.cs:L1031-1032], [src/bflat/Program.cs:L38-39].
- [TS-3](../../docs/architecture/arc42.md#ts-3): `--feature Name=False` enables the feature, because for a well-formed `Name=value` entry any value other than lowercase `false` means true [src/bflat/BuildCommand.cs:L555-564], after entries with no `=`, an empty name or an empty value have been skipped (TS-9) [src/bflat/BuildCommand.cs:L557-559].
- [TS-4](../../docs/architecture/arc42.md#ts-4): `--libc` is not validated [src/bflat/BuildCommand.cs:L352]: in the default library lookup, which `BFLAT_LIB` bypasses [src/bflat/BuildCommand.cs:L355-356], it becomes a path component for Linux targets [src/bflat/BuildCommand.cs:L384-388]; its comparison with `none` is local to the Windows link line, where any other value adds `shcrt.lib` and the `api-ms-win-crt` libraries [src/bflat/BuildCommand.cs:L881-895]; and a separate comparison with `bionic` enables invariant globalization with no OS guard [src/bflat/BuildCommand.cs:L544-547].
- [TS-5](../../docs/architecture/arc42.md#ts-5): the outer `BuildLayouts` semaphore is declared as the target's output but never created [src/bflat/bflat.csproj:L185-188], [src/bflat/bflat.csproj:L189-249], so MSBuild never skips the target as up to date on it; its unconditional self-compile [src/bflat/bflat.csproj:L225] and ZeroLib builds [src/bflat/bflat.csproj:L234-249] run whenever it runs, while the downloads stay skipped while the versioned ZIP exists [src/bflat/bflat.csproj:L103], [src/bflat/bflat.csproj:L114] and the extractions keep their own semaphores [src/bflat/bflat.csproj:L123-183].
- [TS-6](../../docs/architecture/arc42.md#ts-6): documentation and code differ in two places: (a) `README.md` says `DEBUG` is defined when not optimizing [README.md:L113], but neither verb predefines it, because `build-il` adds only `BFLAT` [src/bflat/ILBuildCommand.cs:L79-84], [src/bflat/ILBuildCommand.cs:L184-187] and `build` adds `BFLAT` plus the architecture and OS symbols through the public `CreateCompilation` [src/bflat/BuildCommand.cs:L225-234], [src/bflat/ILBuildCommand.cs:L131-163], while a user can still pass `-d DEBUG` [src/bflat/CommonOptions.cs:L52-54]; and (b) `samples/DynamicLibrary/README.md` says `library.so` [samples/DynamicLibrary/README.md:L11], but without `-o` the default Linux shared-library name is `liblibrary.so` [src/bflat/BuildCommand.cs:L274-298].
- [TS-7](../../docs/architecture/arc42.md#ts-7): `README.md` lists only `X64` and `ARM64` as architecture symbols [README.md:L113], but the front end's mapping also defines `X86` and `ARM` [src/bflat/ILBuildCommand.cs:L144-150], while `--arch` accepts only `x64`, `arm64` and `x86` [src/bflat/BuildCommand.cs:L187-193], so no `--arch` value selects `ARM`.

Further rows for this module, TS-8 to TS-11, TS-19, TS-20, TS-22, TS-28, TS-30 and TS-31, are in [arc42 chapter 11](../../docs/architecture/arc42.md#11-risks-and-technical-debt).
