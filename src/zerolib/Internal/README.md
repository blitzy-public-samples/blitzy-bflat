# zerolib/Internal

This folder holds ZeroLib's runtime contract: the types and methods that compiler-generated code binds to by name. Its core is `StartupCodeHelpers`, a class "that the compiler looks for" [src/zerolib/Internal/Stubs.cs:L56-58], which also holds the "symbols the generated code will need" [src/zerolib/Internal/Stubs.cs:L61-62]. The library-level model these files serve, with no garbage collector, no exceptions, fail-fast errors and freestanding output, is described in [the ZeroLib README](../README.md) and is not repeated here. The `System.*` API that programs call is in [`System/`](../System/README.md).

## Purpose

The folder supplies the runtime services that a ZeroLib program's generated code expects:

- **Startup.** The per-platform parts of `StartupCodeHelpers` supply the command-line arguments on Linux [src/zerolib/Internal/Startup.Unix.cs:L27-45] and Windows [src/zerolib/Internal/Startup.Windows.cs:L27-50], and on UEFI the image entry point `EfiMain` and empty arguments [src/zerolib/Internal/Startup.Efi.cs:L26-50].
- **Allocation.** `RhpNewFast` and `RhpNewArray` allocate objects and arrays through `AllocObject` [src/zerolib/Internal/Stubs.cs:L78-96], [src/zerolib/Internal/Stubs.cs:L137-159].
- **Array stores and reference assignment.** `StelemRef`, exported as `RhpStelemRef`, stores array elements, and `RhpCheckedAssignRef` and `RhpAssignRef` store references [src/zerolib/Internal/Stubs.cs:L103-135].
- **Transitions.** The reverse P/Invoke, P/Invoke and GC-poll hooks are no-ops: "Since we don't have a GC, the transition is a no-op" [src/zerolib/Internal/Stubs.cs:L61-73].
- **Throw helpers.** The index, divide-by-zero and platform throw helpers and `RhpFallbackFailFast` fail fast instead of throwing [src/zerolib/Internal/Stubs.cs:L49-54], [src/zerolib/Internal/Stubs.cs:L75-76].
- **Lazy P/Invoke.** `InteropHelpers` resolves lazily bound native imports on first call and caches the result [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L22-87].

## Key components

| File | Declarations | Role |
| --- | --- | --- |
| [`Stubs.cs`](Stubs.cs) | Namespace `System.Runtime`: `RuntimeExportAttribute`, `RuntimeImportAttribute`, `MethodTable` [src/zerolib/Internal/Stubs.cs:L22-45]. Namespace `Internal.Runtime.CompilerHelpers`: `ThrowHelpers`, and the part of `StartupCodeHelpers` that holds the exported helpers, `AllocObject` and the nested `ArrayElement` struct [src/zerolib/Internal/Stubs.cs:L47-161] | The attributes name native symbols [src/zerolib/Internal/Stubs.cs:L24-33]. `MethodTable` declares the leading type-header fields, of which ZeroLib reads the component size, the base size and the related type [src/zerolib/Internal/Stubs.cs:L35-44], used for allocation sizes [src/zerolib/Internal/Stubs.cs:L81], [src/zerolib/Internal/Stubs.cs:L92] and the array-store type check [src/zerolib/Internal/Stubs.cs:L108]. `ArrayElement` is the element view `StelemRef` writes through [src/zerolib/Internal/Stubs.cs:L98-106] |
| [`Startup.Efi.cs`](Startup.Efi.cs) | The UEFI part of `StartupCodeHelpers`: the imported `ManagedMain` (`__managed__Main`), the exported `EfiMain` and the argument helpers [src/zerolib/Internal/Startup.Efi.cs:L26-50]. Ten sequential-layout structs: `EFI_HANDLE`, `EFI_SIMPLE_TEXT_OUTPUT_PROTOCOL`, `EFI_INPUT_KEY`, `EFI_SIMPLE_TEXT_INPUT_PROTOCOL`, `EFI_TABLE_HEADER`, `EFI_SYSTEM_TABLE`, `EFI_TIME`, `EFI_TIME_CAPABILITIES`, `EFI_RUNTIME_SERVICES`, `EFI_BOOT_SERVICES` [src/zerolib/Internal/Startup.Efi.cs:L52-175] | The structs give ZeroLib typed access to the firmware tables: `AllocatePool` [src/zerolib/Internal/Stubs.cs:L149], console output and input [src/zerolib/System/Console.Efi.cs:L28], [src/zerolib/System/Console.Efi.cs:L55], time [src/zerolib/System/Environment.Efi.cs:L43] and `Stall` [src/zerolib/System/Thread.Efi.cs:L25]. Assumption: their type and member names follow the structures of the UEFI Specification (reason: that specification is external, arc42 reference [10], and is not verified in this run) |
| [`Startup.Unix.cs`](Startup.Unix.cs) | The Linux part of `StartupCodeHelpers`: `InitializeCommandLineArgs` and `GetMainMethodArguments` [src/zerolib/Internal/Startup.Unix.cs:L25-46] | Keeps `argc` and `argv` in process-wide statics and converts them to `string[]` [src/zerolib/Internal/Startup.Unix.cs:L27-45] |
| [`Startup.Windows.cs`](Startup.Windows.cs) | The Windows part of `StartupCodeHelpers`: `InitializeCommandLineArgsW` and `GetMainMethodArguments` [src/zerolib/Internal/Startup.Windows.cs:L25-51] | Parses the process command line itself, because the parameters passed in are "a lie" [src/zerolib/Internal/Startup.Windows.cs:L29-35] |
| [`Runtime/CompilerHelpers/InteropHelpers.cs`](Runtime/CompilerHelpers/InteropHelpers.cs) | `InteropHelpers` with the private `ResolvePInvoke` and `ResolvePInvokeSlow` and the nested `ModuleFixupCell` and `MethodFixupCell` structs [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L22-87] | Loads the module and resolves the symbol of a lazily bound import, caching both in the cells [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L24-68] |

`StartupCodeHelpers` is one partial class spread over `Stubs.cs` and the three `Startup.*.cs` files [src/zerolib/Internal/Stubs.cs:L59], [src/zerolib/Internal/Startup.Efi.cs:L26], [src/zerolib/Internal/Startup.Unix.cs:L25], [src/zerolib/Internal/Startup.Windows.cs:L25].

## Place in the architecture

The folder is part of the ZeroLib building block of the [arc42 building block view](../../../docs/architecture/arc42.md#5-building-block-view). The layout builder runs `build-il` in `src/zerolib` with no file list and one OS and one architecture symbol per output [src/bflat/bflat.csproj:L234-249], so every `*.cs` file under the directory, `Internal/` and `System/` alike, is an input [src/bflat/ILBuildCommand.cs:L64-65], [src/bflat/CommonOptions.cs:L91-97]. Within each build:

- **The compiler looks for the class.** The source comment states: "The compiler can gracefully handle the helpers not being present, but the class itself being absent is unhandled" [src/zerolib/Internal/Stubs.cs:L56-58].
- **One startup part per OS.** `Startup.Efi.cs`, `Startup.Unix.cs` and `Startup.Windows.cs` compile only under `UEFI`, `LINUX` and `WINDOWS` respectively [src/zerolib/Internal/Startup.Efi.cs:L17], [src/zerolib/Internal/Startup.Unix.cs:L17], [src/zerolib/Internal/Startup.Windows.cs:L17], so exactly one contributes to each single-OS build.
- **Entry points.** UEFI images link with `/entry:EfiMain` [src/bflat/BuildCommand.cs:L839-842], so `EfiMain` is the first ZeroLib code that runs. Executables built with a standard library other than `DotNet`, which includes `--stdlib:zero`, enter at `__managed__Main` on Windows [src/bflat/BuildCommand.cs:L843-848] and on Linux, where `--defsym=main=__managed__Main` maps `main` to it [src/bflat/BuildCommand.cs:L934-935]. `EfiMain` reaches the same symbol through `RuntimeImport` [src/zerolib/Internal/Startup.Efi.cs:L28-30]. Assumption: `__managed__Main` is the compiler-generated native entry that runs the startup helpers and then `Main` (reason: that code is generated by ILCompiler and is not in the repository).
- **Link-time binding for Windows.** For Windows targets bflat binds `shell32!CommandLineToArgvW` directly at link time, with the source comment "zerolib uses this" [src/bflat/BuildCommand.cs:L490-497].

## Dependencies

- **`Environment.FailFast`** in `System/`, called on every error path, with one implementation per platform: Windows [src/zerolib/System/Environment.Windows.cs:L33], Linux [src/zerolib/System/Environment.Unix.cs:L33] and UEFI [src/zerolib/System/Environment.Efi.cs:L26].
- **`Object.EfiSystemTable` and `Object.SetEfiSystemTable`** [src/zerolib/System/Object.Efi.cs:L27-28]: `EfiMain` stores the system table [src/zerolib/Internal/Startup.Efi.cs:L35], and `AllocObject` reaches Boot Services through it [src/zerolib/Internal/Stubs.cs:L149].
- **The `String(char*)` and `String(sbyte*)` constructors** [src/zerolib/System/String.cs:L40-41], [src/zerolib/System/String.cs:L54-55], which convert the arguments on Windows [src/zerolib/Internal/Startup.Windows.cs:L46] and Linux [src/zerolib/Internal/Startup.Unix.cs:L41].
- **`Object.m_pMethodTable` and `Unsafe.As`**: the object header field whose layout "is a contract with the compiler" [src/zerolib/System/Object.cs:L24-25] and the intrinsic cast [src/zerolib/System/Runtime/CompilerServices/Unsafe.cs:L29-30], which `StelemRef` uses [src/zerolib/Internal/Stubs.cs:L106-113].
- **Operating-system and firmware interfaces**: `kernel32` [src/zerolib/Internal/Stubs.cs:L140-141], `shell32` [src/zerolib/Internal/Startup.Windows.cs:L40-41], `libSystem.Native` [src/zerolib/Internal/Stubs.cs:L144-145] and UEFI Boot Services [src/zerolib/Internal/Stubs.cs:L149]. The library README's [Dependencies](../README.md#dependencies) section lists them per platform, together with the native helper objects linked with ZeroLib.

The `System.*` side of these dependencies is described in the [System README](../System/README.md).

## Main use cases

- **Process start** on each platform, through the argument helpers on Linux [src/zerolib/Internal/Startup.Unix.cs:L27-45] and Windows [src/zerolib/Internal/Startup.Windows.cs:L27-50] and through `EfiMain` on UEFI [src/zerolib/Internal/Startup.Efi.cs:L32-49] (see Data flows).
- **Object and array allocation** [src/zerolib/Internal/Stubs.cs:L78-96], which ZeroLib's own strings also use [src/zerolib/System/String.cs:L72-79]. Assumption: generated code calls `RhpNewFast` and `RhpNewArray` for its allocations (reason: the call sites are generated by ILCompiler and are not in the repository).
- **Array element store** with an exact type check [src/zerolib/Internal/Stubs.cs:L103-123].
- **First-call P/Invoke resolution** for native imports that bflat does not bind directly at link time [src/bflat/BuildCommand.cs:L488-508], [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L24-68].

The [Snake sample](../../../samples/Snake/README.md) is the repository's ZeroLib program [samples/Snake/README.md:L9-15]. Run in the sample's directory, the first command builds it as a native executable for the current platform, and the other two build the same sources as a UEFI boot application [samples/Snake/README.md:L25-30], which enters at `EfiMain` [src/bflat/BuildCommand.cs:L839-842]:

```console
$ bflat build --stdlib:zero
$ mkdir -p efi/boot
$ bflat build --stdlib:zero --os:uefi -o:efi/boot/bootx64.efi
```

`--stdlib` is declared at [src/bflat/CommonOptions.cs:L37-39], `--os` at [src/bflat/BuildCommand.cs:L72-75] and `-o` at [src/bflat/CommonOptions.cs:L45-50]. These commands are documented, not run in this documentation run.

## Configuration

These files are configured only at compile time, by the OS preprocessor symbol, which the layout builder passes with `-d` [src/bflat/bflat.csproj:L234-249] and `bflat build` predefines for its target [src/bflat/BuildCommand.cs:L225-234], [src/bflat/ILBuildCommand.cs:L142-157]:

- **`UEFI`, `LINUX`, `WINDOWS`** select the `Startup.*.cs` part [src/zerolib/Internal/Startup.Efi.cs:L17], [src/zerolib/Internal/Startup.Unix.cs:L17], [src/zerolib/Internal/Startup.Windows.cs:L17], the allocator branch of `AllocObject` [src/zerolib/Internal/Stubs.cs:L139-150] and the loader branches of `ResolvePInvokeSlow` [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L37-47], [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L52-62].
- **No OS symbol.** When none of the three is defined, the build stops at `#error Nope` in `AllocObject` [src/zerolib/Internal/Stubs.cs:L151-152].

No architecture symbol is tested in this folder [`git grep -n -E "#(el)?if .*(X64|ARM64|X86)" 5c2a614 -- src/zerolib/Internal`: no match], and no environment variable is read [`git grep -n GetEnvironmentVariable 5c2a614 -- src/zerolib`: no match].

## Data flows

**Arguments.** Each platform gets its arguments differently:

- **Linux.** `InitializeCommandLineArgs` stores `argc` and `argv` in the statics `s_argc` and `s_argv` [src/zerolib/Internal/Startup.Unix.cs:L27-34]; `GetMainMethodArguments` later converts `argv[1]` onwards into a new `string[]` [src/zerolib/Internal/Startup.Unix.cs:L36-45].
- **Windows.** `InitializeCommandLineArgsW` ignores its parameters [src/zerolib/Internal/Startup.Windows.cs:L27-30]; `GetMainMethodArguments` parses `GetCommandLineW()` with `CommandLineToArgvW` and converts every entry after the first [src/zerolib/Internal/Startup.Windows.cs:L32-50].
- **UEFI.** `EfiMain` calls the managed entry with `argc` 0 and a null `argv` [src/zerolib/Internal/Startup.Efi.cs:L36]; `InitializeCommandLineArgsW` does nothing and `GetMainMethodArguments` returns an empty array [src/zerolib/Internal/Startup.Efi.cs:L41-49].

Assumption: compiler-generated startup code calls these helpers (reason: that code is part of ILCompiler, not of the repository).

**Allocation.** `RhpNewFast` requests the type's base size from `AllocObject` and writes the `MethodTable` pointer into the first word [src/zerolib/Internal/Stubs.cs:L78-84]. `RhpNewArray` fails fast on a negative count, requests the base size plus the count times the component size, and writes the `MethodTable` pointer and the count [src/zerolib/Internal/Stubs.cs:L86-96]. `AllocObject` takes the block from the platform allocator and fails fast when it gets none [src/zerolib/Internal/Stubs.cs:L137-159]. ZeroLib's own strings allocate through the same helper, imported by `String.FastNewString` as `RhpNewArray` [src/zerolib/System/String.cs:L72-79].

**Array stores.** `StelemRef` addresses the element first, then stores a null without a type check, or a non-null object only when its `MethodTable` equals the array's element type, failing fast otherwise [src/zerolib/Internal/Stubs.cs:L103-123]. `RhpCheckedAssignRef` and `RhpAssignRef` are plain pointer stores with no write barrier [src/zerolib/Internal/Stubs.cs:L125-135].

**P/Invoke resolution.** `ResolvePInvoke` returns the cell's cached `Target` when it is set [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L24-30]. Otherwise `ResolvePInvokeSlow` loads the module named by the module cell if its `Handle` is unset, stores the handle, resolves `MethodName` in it, stores the address in `Target` and returns it, failing fast if either step yields nothing [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L32-68]. Later calls through the same cell take the cached path. Assumption: the compiler-generated import stub passes its `MethodFixupCell` to `ResolvePInvoke` and fills the name fields (reason: the stub and the cells' initial contents are generated by ILCompiler and are not in the repository).

## Design patterns

- **Symbol-level export and import.** `RuntimeExport` names the native symbol a method is exported under, and `RuntimeImport` the symbol an extern method binds to; neither constructor stores anything [src/zerolib/Internal/Stubs.cs:L24-33]. Every `RuntimeImport` in the repository passes `"*"`, an asterisk and not an empty string, as the library [src/zerolib/Internal/Startup.Efi.cs:L28], [src/zerolib/System/Math.cs:L213-241], [src/zerolib/System/String.cs:L77], [`git grep -n -e 'RuntimeImport(' --and --not -e 'RuntimeImport("\*", "' 5c2a614 -- src`: no match]. What `"*"` means to ILCompiler is not established in the repository.
- **Compiler-known names.** The runtime contract binds by name, not by API: helper symbols such as `RhpNewFast`, `RhpNewArray` and `RhpStelemRef` [src/zerolib/Internal/Stubs.cs:L78-103], and the class `StartupCodeHelpers` that the compiler looks for [src/zerolib/Internal/Stubs.cs:L56-59].
- **Cached fixup cells.** A lazily bound import keeps its module handle and target address in cells: `ResolvePInvokeSlow` writes them once resolved, and `ResolvePInvoke` returns the cached target when it is set, with no synchronisation on either side [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L24-68].
- **Fail-fast.** Error paths call `Environment.FailFast(null)` instead of throwing [src/zerolib/Internal/Stubs.cs:L49-54], [src/zerolib/Internal/Stubs.cs:L155-156], [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L48-49], [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L64-65]. The model is described in the [ZeroLib README](../README.md) and in [arc42 §8.6](../../../docs/architecture/arc42.md#86-zerolib-fail-fast-model).
- **Per-platform partial classes.** `StartupCodeHelpers` is split into one part per OS, each compiled only under its symbol [src/zerolib/Internal/Startup.Efi.cs:L17], [src/zerolib/Internal/Startup.Unix.cs:L17], [src/zerolib/Internal/Startup.Windows.cs:L17].
- **Local native imports.** Each `DllImport` in this folder is a local `extern` function declared inside the method that calls it [src/zerolib/Internal/Stubs.cs:L140-145], [src/zerolib/Internal/Startup.Windows.cs:L37-41], [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L40-61].

## Known limitations

- **Allocation and lazy-binding defects.** The array size is reduced modulo 2^32 and can undersize the block ([TS-15](../../../docs/architecture/arc42.md#ts-15)); Linux and UEFI allocations carry no zero-initialisation guarantee ([TS-16](../../../docs/architecture/arc42.md#ts-16)); and lazy binding uses the operating system's default library search order ([TS-17](../../../docs/architecture/arc42.md#ts-17)). The library README's [Known limitations](../README.md#known-limitations) section gives the evidence for each.
- **Unsynchronised fixup cells.** `ResolvePInvokeSlow` reads and writes the module handle and the target address without locking [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L35-38], [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L53-58], so concurrent first calls can each load and resolve; no once-only resolution is guaranteed.
- **`EfiMain` never returns.** It is declared `long`, but after the managed entry returns it spins forever [src/zerolib/Internal/Startup.Efi.cs:L33-38].
- **No lazy binding on UEFI.** `ResolvePInvokeSlow` has loader branches only for `WINDOWS` and `LINUX`, so on UEFI the module handle stays unset and resolution fails fast [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L35-49].
- **Linux `argc` precondition ([TS-32](../../../docs/architecture/arc42.md#ts-32)).** `GetMainMethodArguments` allocates `new string[s_argc - 1]` without checking `argc` [src/zerolib/Internal/Startup.Unix.cs:L38], so it requires an `argc` of at least 1.
- **Windows argument buffer.** The array that `CommandLineToArgvW` returns is never freed [src/zerolib/Internal/Startup.Windows.cs:L32-50], [`git grep -n LocalFree 5c2a614 -- src/zerolib`: no match].
- **No array covariance.** Storing an object whose `MethodTable` differs from the array's element type fails fast, so the covariant store that the source comment `/* covariance */` marks is not supported [src/zerolib/Internal/Stubs.cs:L113-114].
- **Uncommented units ([R-22](../../../docs/architecture/arc42.md#r-22)).** These units carry no XML comment, because the code does not establish their contract: `Stubs.cs` `RuntimeImportAttribute(string lib)` [src/zerolib/Internal/Stubs.cs:L31]; `Startup.Efi.cs` `EFI_TIME_CAPABILITIES.Resolution`, `EFI_TIME_CAPABILITIES.Accuracy` and `EFI_TIME_CAPABILITIES.SetsToZero` [src/zerolib/Internal/Startup.Efi.cs:L130-132]; `Runtime/CompilerHelpers/InteropHelpers.cs` `ModuleFixupCell.CallingAssemblyType` and `ModuleFixupCell.DllImportSearchPathAndCookie` [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L75-76].

The full list of defects and risks, with their countermeasures, is in [arc42 chapter 11](../../../docs/architecture/arc42.md#11-risks-and-technical-debt). Terms such as ZeroLib and layout are defined in [the glossary](../../../docs/architecture/arc42.md#12-glossary).
