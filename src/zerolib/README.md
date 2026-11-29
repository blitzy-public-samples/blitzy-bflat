# ZeroLib minimal runtime library

There are two guiding principles:

1. Public API surface that doesn't exist in .NET cannot be added (i.e. source code compilable against zerolib needs to be compilable against .NET).
2. APIs that do hidden allocations cannot be added. If an API returns a fresh object instance, it's all good. If an API allocates as part of it's operation and doesn't return that as result, it's not good. We don't have a GC. This is all memory leaks.

To work in this codebase, simply add a file with a `Main` to this directory and `bflat build --stdlib:none`. You'll get a tight inner dev loop. But you can do things differently; more power to you.

## Purpose

ZeroLib is the minimal standard library that `--stdlib:zero` selects [src/bflat/CommonOptions.cs:L37-39], [src/bflat/BuildCommand.cs:L318-319]. The layout builder compiles it for Windows, Linux and UEFI targets [src/bflat/bflat.csproj:L234-249], and UEFI targets are supported only with it [README.md:L28]. Programs built on it have no garbage collector and no exception handling [samples/Snake/README.md:L5], [src/zerolib/README.md:L6]; the Snake sample documents the result as a self-contained executable of 10-50 kB [samples/Snake/README.md:L19] and as a UEFI boot application that runs on bare metal [samples/Snake/README.md:L23]. ZeroLib and the UEFI target define the freestanding programs bflat produces, not bflat's own hosting model: bflat itself is the `src/bflat` process, which reads its layout under `HomePath` [src/bflat/CommonOptions.cs:L89]. [arc42 §8.6](../../docs/architecture/arc42.md#86-zerolib-fail-fast-model) states the same distinction and describes the fail-fast model.

## Key components

Both folders compile into one assembly: the layout builder runs the compiler in `src/zerolib` with no file list [src/bflat/bflat.csproj:L234-249], so every `*.cs` file under this directory is an input [src/bflat/CommonOptions.cs:L91-97], and the OS symbol decides which per-platform files contribute code [src/zerolib/Internal/Startup.Efi.cs:L17], [src/zerolib/Internal/Startup.Unix.cs:L17], [src/zerolib/Internal/Startup.Windows.cs:L17].

- [`Internal/`](Internal/README.md) holds the runtime contract that compiler-generated code binds to by native symbol name. Methods marked with `RuntimeExport` [src/zerolib/Internal/Stubs.cs:L24-27] supply the transition and GC-poll hooks, the fail-fast fallback, the allocation helpers and the array-store and reference-assignment helpers [src/zerolib/Internal/Stubs.cs:L61-135]. They sit in `StartupCodeHelpers`, "a class that the compiler looks for" [src/zerolib/Internal/Stubs.cs:L56-59], whose per-platform parts also supply the command-line arguments [src/zerolib/Internal/Startup.Unix.cs:L25-46], [src/zerolib/Internal/Startup.Windows.cs:L25-51] and, on UEFI, the `EfiMain` entry [src/zerolib/Internal/Startup.Efi.cs:L32-39]. `InteropHelpers` resolves lazily bound P/Invoke targets on first call [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L24-68].
- [`System/`](System/README.md) holds the `System.*` API subset that programs call. Under the first principle above, source code that compiles against it must also compile against .NET [src/zerolib/README.md:L5].

The two folder READMEs describe their files; this README holds the library-level model they share.

## Place in the architecture

ZeroLib is the ZeroLib building block of [arc42 §5.1](../../docs/architecture/arc42.md#51-whitebox-overall-system) in the [building block view](../../docs/architecture/arc42.md#5-building-block-view). It reaches the compiler only as files in the layout: for every host layout [src/bflat/bflat.csproj:L185-187], after bflat has compiled itself [src/bflat/bflat.csproj:L225], the layout builder runs the compiler through the SDK's `RunCommand` property as `build-il --deterministic --stdlib:none -d <OS> -d <ARCH>` with `src/zerolib` as working directory, once per output: seven `lib/<os>/<arch>/zerolib.dll` files (Linux x64 and arm64; Windows x64, arm64 and x86; UEFI x64 and arm64) and `ref/zerolib.dll`, which is built with the `LINUX` and `X64` symbols [src/bflat/bflat.csproj:L234-249].

Under `--stdlib:zero`, the C# compilation references `ref/zerolib.dll` [src/bflat/CommonOptions.cs:L106-109], [src/bflat/BuildCommand.cs:L168], [src/bflat/BuildCommand.cs:L225-234]. The native compilation searches each directory of the library path, `lib/<os>/<arch>[/<libc>]` and its parents [src/bflat/BuildCommand.cs:L352-395], for `zerolib.dll` [src/bflat/BuildCommand.cs:L134-144], [src/bflat/BuildCommand.cs:L397-406] and uses `zerolib` as the system module [src/bflat/BuildCommand.cs:L318-319]. For every standard library other than `DotNet`, the build handler also sets the process-wide `SettingsTunnel` flags: `ZerolibLike` on, and GC information, EH information and GS cookies off [src/bflat/BuildCommand.cs:L321-329].

## Dependencies

ZeroLib has no project file and therefore no package reference [`git ls-tree -r --name-only 5c2a614 src/zerolib`: no project file]. It depends only on operating-system and firmware interfaces and on two native helper objects:

- Windows: `kernel32` for allocation [src/zerolib/Internal/Stubs.cs:L140-141] and `shell32` for command-line parsing [src/zerolib/Internal/Startup.Windows.cs:L40-41].
- Linux: `libSystem.Native` for allocation and lazy binding [src/zerolib/Internal/Stubs.cs:L144-145], [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L45-46]; Zero builds link it with `-lSystem.Native` [src/bflat/BuildCommand.cs:L979-981].
- UEFI: Boot Services and Runtime Services, reached through the system table that `EfiMain` stores [src/zerolib/Internal/Startup.Efi.cs:L35], for example `AllocatePool` [src/zerolib/Internal/Stubs.cs:L149] and `GetTime` [src/zerolib/System/Environment.Efi.cs:L43].
- `zerolibnative.obj`, which the link adds by name for Zero builds of PE targets, Windows and UEFI, on arm64 or x86 [src/bflat/BuildCommand.cs:L818], [src/bflat/BuildCommand.cs:L875-879]. The copy extracted into the `windows-arm64` library directory is also copied into `lib/uefi/arm64` [src/bflat/bflat.csproj:L163-168].
- `libzerolibnative.o`, which the link adds from the first library directory for Zero builds of Linux arm64 targets [src/bflat/BuildCommand.cs:L990-994].

The sources of the two native helper objects are not in the repository [`git ls-tree -r --name-only 5c2a614`: no zerolibnative file]. Assumption: both ship in the pinned target library archives that the layout builder extracts into `lib/` [src/bflat/bflat.csproj:L159-168] (reason: the archive contents are not in the repository).

## Main use cases

The [Snake sample](../../samples/Snake/README.md) is the repository's ZeroLib program. Run in the sample's directory, this command builds it as a native executable for the current platform, as the sample documents [samples/Snake/README.md:L13-15]:

```console
$ bflat build --stdlib:zero
```

`--stdlib` is declared at [src/bflat/CommonOptions.cs:L37-39], and with no file list every `*.cs` file under the current directory is compiled [src/bflat/CommonOptions.cs:L91-97]. `--os:windows` and `--os:linux` cross-compile the same sources [samples/Snake/README.md:L17]. The same sources also build as a UEFI boot application [samples/Snake/README.md:L27-30]:

```console
$ mkdir -p efi/boot
$ bflat build --stdlib:zero --os:uefi -o:efi/boot/bootx64.efi
```

`--os` is declared at [src/bflat/BuildCommand.cs:L72-75] and `-o` at [src/bflat/CommonOptions.cs:L45-50].

Work on ZeroLib itself uses the development loop described above: add a file with a `Main` to this directory and build it with `--stdlib:none` [src/zerolib/README.md:L8]:

```console
$ bflat build --stdlib:none
```

With `--stdlib:none` and no references, the compiled module is its own system module [src/bflat/BuildCommand.cs:L316-317], so the ZeroLib sources and the added `Main` compile into one program. No command in this README was run for this documentation.

## Configuration

ZeroLib is configured only at compile time, by preprocessor symbols and the `--stdlib` option; it reads no environment variable [`git grep -n GetEnvironmentVariable 5c2a614 -- src/zerolib`: no match].

- The OS symbols `WINDOWS`, `LINUX` and `UEFI` select the per-platform files and the allocator and lazy-binding branches [src/zerolib/Internal/Stubs.cs:L139-153], [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L37-47]; with none of them defined, the build stops at `#error Nope` [src/zerolib/Internal/Stubs.cs:L151-152].
- The architecture symbols `X64`, `ARM64` and `X86` select pointer-width-dependent code, for example the bounds check of `Span` [src/zerolib/System/Span.cs:L56-64].
- The layout builder passes one OS and one architecture symbol with `-d` [src/bflat/bflat.csproj:L234-249], because `build-il` predefines only `BFLAT` [src/bflat/ILBuildCommand.cs:L184-187]. `bflat build`, as used in the development loop, predefines the target's OS and architecture symbols itself [src/bflat/ILBuildCommand.cs:L142-157].
- `--stdlib` selects `DotNet`, `None` or `Zero` for the program being built [src/bflat/CommonOptions.cs:L37-39], [src/bflat/CommonOptions.cs:L151-156].

## Data flows

**Compile time.** The layout builder compiles the sources once per OS and architecture into `lib/<os>/<arch>/zerolib.dll` and once into `ref/zerolib.dll` [src/bflat/bflat.csproj:L234-249]. A `--stdlib:zero` build compiles the program's C# against `ref/zerolib.dll` [src/bflat/CommonOptions.cs:L106-109], [src/bflat/BuildCommand.cs:L225-234], then compiles it natively with the target's `zerolib.dll` from the library path as the system module `zerolib` [src/bflat/BuildCommand.cs:L318-319], [src/bflat/BuildCommand.cs:L397-411].

**Start-up.** The linker entry is `__managed__Main` for Zero executables on Windows [src/bflat/BuildCommand.cs:L843-848] and on Linux, where `--defsym=main=__managed__Main` maps `main` to it [src/bflat/BuildCommand.cs:L934-935], or `EfiMain` on UEFI [src/bflat/BuildCommand.cs:L841]. `EfiMain` stores the system table, calls the managed entry with no arguments and never returns [src/zerolib/Internal/Startup.Efi.cs:L32-39]. Assumption: compiler-generated startup code then calls the `StartupCodeHelpers` argument helpers (reason: that code is part of ILCompiler, not of the repository).

**Allocation.** Allocations go through `RhpNewFast` and `RhpNewArray`, which call `AllocObject` and write the `MethodTable` pointer, and for arrays the element count, into the new block [src/zerolib/Internal/Stubs.cs:L78-96]; `AllocObject` takes the memory from the platform allocator [src/zerolib/Internal/Stubs.cs:L137-159]. Nothing is ever freed [src/zerolib/README.md:L6].

**Errors.** Errors end in `Environment.FailFast` at the sites listed under Known limitations.

## Design patterns

- **Per-platform partial classes.** `StartupCodeHelpers` is one partial class whose platform parts each compile only under their OS symbol [src/zerolib/Internal/Startup.Efi.cs:L17], [src/zerolib/Internal/Startup.Unix.cs:L17], [src/zerolib/Internal/Startup.Windows.cs:L17]; the same split runs through `System/`, for example the UEFI part of `Environment` [src/zerolib/System/Environment.Efi.cs:L17-24].
- **.NET names as the contract.** Types are declared under the names the compiler and .NET code expect, such as `System.Object`, whose layout "is a contract with the compiler" [src/zerolib/System/Object.cs:L19-25], and `System.Runtime.RuntimeExportAttribute` [src/zerolib/Internal/Stubs.cs:L22-27], so code written against those names compiles against both ZeroLib and .NET, as the first principle requires [src/zerolib/README.md:L5].
- **Symbol-level export.** Runtime helpers carry `RuntimeExport` with fixed native symbol names, such as `RhpNewFast` and `RhpStelemRef`, for "symbols the generated code will need" [src/zerolib/Internal/Stubs.cs:L61-135].
- **Fail-fast instead of exceptions.** Error paths call `Environment.FailFast(null)` instead of throwing [src/zerolib/Internal/Stubs.cs:L49-54], [src/zerolib/Internal/Stubs.cs:L155-156].
- **No hidden allocations.** An API may allocate only the object it returns, because nothing is ever freed [src/zerolib/README.md:L6].

## Known limitations

- **No garbage collector.** Nothing is ever freed: "We don't have a GC. This is all memory leaks." [src/zerolib/README.md:L6].
- **No exceptions.** Errors call `Environment.FailFast` at these sites: the `ThrowHelpers` for index, divide-by-zero and platform errors [src/zerolib/Internal/Stubs.cs:L49-54], `RhpFallbackFailFast` [src/zerolib/Internal/Stubs.cs:L75-76], a negative array count [src/zerolib/Internal/Stubs.cs:L89-90], an array-store type mismatch, with no covariance [src/zerolib/Internal/Stubs.cs:L113-114], a failed allocation [src/zerolib/Internal/Stubs.cs:L155-156], and a failed lazy library or symbol binding [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L48-49], [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L64-65].
- **Array size reduced modulo 2^32 ([TS-15](../../docs/architecture/arc42.md#ts-15)).** `RhpNewArray` sizes the block as `(uint)(pMT->_uBaseSize + numElements * pMT->_usComponentSize)` [src/zerolib/Internal/Stubs.cs:L92], with `_uBaseSize` a `uint` and `_usComponentSize` a `ushort` [src/zerolib/Internal/Stubs.cs:L37], [src/zerolib/Internal/Stubs.cs:L39]. Under the C# numeric-promotion rules in an unchecked context (external: C# language reference, arc42 reference [8]), the `int` product can wrap, the `uint` plus `int` sum is computed as `long` and the cast keeps the low 32 bits, so the allocated size is the intended size reduced modulo 2^32, exact when the intended size fits in 32 bits and smaller otherwise, while the header still records the original count [src/zerolib/Internal/Stubs.cs:L94] and later element writes can run past the block.
- **No zero-initialisation guarantee on Linux and UEFI ([TS-16](../../docs/architecture/arc42.md#ts-16)).** `AllocObject` calls `SystemNative_Malloc` on Linux and `AllocatePool` on UEFI without requesting zeroed memory [src/zerolib/Internal/Stubs.cs:L143-150]; only the Windows path calls `LocalAlloc(0x40, …)` [src/zerolib/Internal/Stubs.cs:L139-142], whose flag requests zero-initialised memory according to the Win32 documentation (external, arc42 reference [11]). The code shows only that zeroing is not requested, not that the memory is nonzero.
- **Default library search order ([TS-17](../../docs/architecture/arc42.md#ts-17)).** Lazy binding passes only the module name to `LoadLibraryA` on Windows or `SystemNative_LoadLibrary` on Linux, so the operating system's default library search order applies [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L37-47].
- **No GS cookies ([TS-18](../../docs/architecture/arc42.md#ts-18)).** Zero and None builds turn off GS cookie emission for the whole compilation [src/bflat/BuildCommand.cs:L321-326].
- **Secure Boot.** The Snake sample's Hyper-V instructions for its `.efi` image require Secure Boot to be disabled [samples/Snake/README.md:L65].

The full list of defects and risks, with their countermeasures, is in [arc42 chapter 11](../../docs/architecture/arc42.md#11-risks-and-technical-debt). Terms such as ZeroLib, layout and NativeAOT are defined in [the glossary](../../docs/architecture/arc42.md#12-glossary) rather than here.
