# bflat.Tests

This folder holds `bflat.Tests`, the xUnit project [src/bflat.Tests/bflat.Tests.csproj:L8-17] that tests bflat end to end: it compiles a C# snippet with a compiler taken from a built layout, runs the produced native binary and checks its output [src/bflat.Tests/BflatCompilation.cs:L65-86], [src/bflat.Tests/BflatCompilation.cs:L26-63], [src/bflat.Tests/BflatCompilationResult.cs:L9-32]. It targets `net10.0` [src/bflat.Tests/bflat.Tests.csproj:L4] and has no `ProjectReference` to the compiler project [src/bflat.Tests/bflat.Tests.csproj:L1-20]. Terms such as layout are defined in [the glossary](../../docs/architecture/arc42.md#12-glossary).

## Purpose

The project is an end-to-end harness: its test compiles a one-line C# program with a built layout compiler, runs the binary and asserts its output [src/bflat.Tests/UnitTest1.cs:L8-12]. It exercises the compiler as a shipped artefact through its command line, never through the compiler's internal classes: the project references no other project [`git grep -n ProjectReference 5c2a614 -- src/bflat.Tests`: no match] and starts the compiler as a child process [src/bflat.Tests/BflatCompilation.cs:L41-47].

## Key components

| File | Role |
| --- | --- |
| `BflatCompilation.cs` | The harness class `BflatCompilation`: its constructors locate a layout compiler, and `Build` runs `bflat build` on a snippet [src/bflat.Tests/BflatCompilation.cs:L10-87] |
| `BflatCompilationResult.cs` | The positional record `BflatCompilationResult(BinaryName, StdErr, StdOut)` and its `Run` method, which executes the produced binary and asserts its output and exit code [src/bflat.Tests/BflatCompilationResult.cs:L7-34]; `StdErr` and `StdOut` hold the compiler's captured streams [src/bflat.Tests/BflatCompilation.cs:L54-62] |
| `UnitTest1.cs` | The class `UnitTest1` with its single xUnit fact, `Test1` [src/bflat.Tests/UnitTest1.cs:L6-13] |
| `bflat.Tests.csproj` | SDK-style test project with four package references and no project reference [src/bflat.Tests/bflat.Tests.csproj:L1-20] |

## Place in the architecture

The project is the test harness building block of [arc42 chapter 5](../../docs/architecture/arc42.md#5-building-block-view), and its two time limits [src/bflat.Tests/BflatCompilation.cs:L48], [src/bflat.Tests/BflatCompilationResult.cs:L18] underlie the quality scenarios QS-01 and QS-02 of [arc42 chapter 10](../../docs/architecture/arc42.md#10-quality-requirements). It is a black-box consumer of `layouts/<os>-<arch>/bflat`, or `bflat.exe` on Windows hosts, which it finds by walking up from the directory of the test assembly [src/bflat.Tests/BflatCompilation.cs:L65-86]; the layout is its integration contract, as recorded in [ADR-007](../../docs/architecture/arc42.md#adr-007). The walk checks `layouts/<tuple>/<compiler>` in that directory and in each ancestor, stopping before the file-system root [src/bflat.Tests/BflatCompilation.cs:L71-83], and the constructor, which runs this lookup [src/bflat.Tests/BflatCompilation.cs:L22], throws an `Exception` that asks whether the layouts were built when nothing is found [src/bflat.Tests/BflatCompilation.cs:L85].

`BuildLayouts` creates `layouts/` at the repository root [BUILDING.md:L46], rooted by `LayoutsDirectory` [src/Directory.Build.props:L3], with one folder per host tuple, `windows-x64`, `windows-arm64`, `linux-glibc-x64` and `linux-glibc-arm64` [src/bflat/bflat.csproj:L46-61], [src/bflat/bflat.csproj:L193], and writes the compiler into each folder [src/bflat/bflat.csproj:L216]. Assumption: the walk passes the repository root, where `layouts/` lies (reason: neither the test project nor `src/Directory.Build.props` sets an output path [src/bflat.Tests/bflat.Tests.csproj:L1-20], [src/Directory.Build.props:L1-5], so the test assembly is built below the project folder by SDK default, which the repository does not state).

The parameterless constructor selects the host's OS part, `windows` on Windows and `linux-glibc` otherwise, and the lowercase process architecture; the `(osPart, archPart)` constructor selects another layout tuple, and `osPart` also sets the output's executable suffix, `.exe` for `windows` and none otherwise [src/bflat.Tests/BflatCompilation.cs:L15-24]. The compiler's file name, `bflat.exe` or `bflat`, follows the host OS and not `osPart` [src/bflat.Tests/BflatCompilation.cs:L69], while `BuildLayouts` names each layout's compiler after that layout's OS [src/bflat/bflat.csproj:L195-196], so against `BuildLayouts` output only tuples of the host OS resolve.

The harness emulates nothing: it starts the found compiler directly [src/bflat.Tests/BflatCompilation.cs:L41-47] and then the binary that compiler produced [src/bflat.Tests/BflatCompilationResult.cs:L9-32]. A local run therefore needs a compatible layout above the test assembly and a host that can execute both that compiler and its output.

The workflow runs the tests only on `ubuntu-latest` [.github/workflows/cicd.yml:L18] and only in CI mode, when the dispatch input `version` is empty [.github/workflows/cicd.yml:L116-118], after the layouts are built, debloated and their compiler symbols moved out [.github/workflows/cicd.yml:L34-57]; there the parameterless constructor selects a `linux-glibc` tuple [src/bflat.Tests/BflatCompilation.cs:L16].

## Dependencies

- `Microsoft.NET.Test.Sdk` 16.11.0, `xunit` 2.4.1, `xunit.runner.visualstudio` 2.4.3 and `coverlet.collector` 3.1.0 [src/bflat.Tests/bflat.Tests.csproj:L8-17].
- A built layout for each tested host tuple. The project has no project reference to `src/bflat` [src/bflat.Tests/bflat.Tests.csproj:L1-20], so the layouts are built separately and beforehand (see Main use cases).
- Bootstrapping the layouts needs a GitHub PAT for package restore, as [BUILDING.md](../../BUILDING.md) describes [BUILDING.md:L3-24]; running the tests against compatible layouts already present does not use it, because the test project names no package source and references no other project [src/bflat.Tests/bflat.Tests.csproj:L1-20]. In CI the GitHub Packages source is registered from `src/bflat` [.github/workflows/cicd.yml:L30-33].
- Assumption: the four test packages restore from the default NuGet source (reason: no NuGet configuration is tracked [`git ls-tree -r --name-only 5c2a614`: no nuget.config], and the GitHub Packages configuration that BUILDING.md describes lives in `src/bflat/` [BUILDING.md:L7]).

## Main use cases

From the repository root, build the layouts, then run the tests [BUILDING.md:L43], [.github/workflows/cicd.yml:L118]:

```console
$ dotnet build src/bflat/bflat.csproj -t:BuildLayouts
$ dotnet test src/bflat.Tests/bflat.Tests.csproj
```

Both commands are taken from the repository's build instructions and workflow; neither was run for this documentation. CI builds the layouts with `-c:Release` [.github/workflows/cicd.yml:L36], and its test step passes no configuration [.github/workflows/cicd.yml:L118].

A test uses the harness as a fluent chain, `new BflatCompilation().Build(source).Run(expectedOutput)`, as `Test1` does with a one-line hello program and the expected output `Hello` followed by `Environment.NewLine` [src/bflat.Tests/UnitTest1.cs:L11]. Extra `bflat build` arguments go in `Build`'s optional second parameter, `arguments`, which is inserted verbatim after `build` and before the quoted source path, so the caller quotes any argument that contains spaces [src/bflat.Tests/BflatCompilation.cs:L26-39]. `Run` without an argument checks only the exit code [src/bflat.Tests/BflatCompilationResult.cs:L9], [src/bflat.Tests/BflatCompilationResult.cs:L26-31].

## Configuration

The harness has no configuration. It reads no environment variable [`git grep -n GetEnvironmentVariable 5c2a614 -- src/bflat.Tests`: no match]. It does not use `LayoutsDirectory`, declared in [src/Directory.Build.props:L3] [`git grep -n LayoutsDirectory 5c2a614 -- src/bflat.Tests`: no match]; discovery walks parent directories instead [src/bflat.Tests/BflatCompilation.cs:L71-83]. The project file declares only `TargetFramework` [src/bflat.Tests/bflat.Tests.csproj:L3-5]. The 30,000 ms limits for the compile and the run are fixed in code [src/bflat.Tests/BflatCompilation.cs:L48], [src/bflat.Tests/BflatCompilationResult.cs:L18].

## Data flows

`Test1` drives one pass through these steps [src/bflat.Tests/UnitTest1.cs:L11]:

1. The constructor resolves the compiler path from the layout tuple and stores the executable suffix [src/bflat.Tests/BflatCompilation.cs:L15-24], [src/bflat.Tests/BflatCompilation.cs:L65-86].
2. `Build` takes a temporary base path from `Path.GetTempFileName()` and writes the snippet to `<base>.cs` [src/bflat.Tests/BflatCompilation.cs:L28-29].
3. It runs `bflat build <arguments> "<base>.cs" -o:"<base><suffix>"` as a child process with standard output and standard error redirected [src/bflat.Tests/BflatCompilation.cs:L31-47]; what `bflat build` does internally is described in the compiler README's [Data flows](../bflat/README.md#data-flows).
4. It waits up to 30,000 ms and, on expiry, kills the process tree and throws an `Exception` with the message `Timed out` [src/bflat.Tests/BflatCompilation.cs:L48-52]. It then reads both streams and throws an `Exception` with both streams in its message when the exit code is non-zero [src/bflat.Tests/BflatCompilation.cs:L54-60]; otherwise it returns a `BflatCompilationResult` holding the binary path and the two streams [src/bflat.Tests/BflatCompilation.cs:L62].
5. `Run` starts the binary, waits up to 30,000 ms under the same timeout rule, reads its standard output, asserts it when an expectation is given, then asserts exit code 0 [src/bflat.Tests/BflatCompilationResult.cs:L9-32].

In short: a temporary source file, then `bflat build … -o:`, then the binary is run and its stdout and exit code 0 are asserted [src/bflat.Tests/BflatCompilation.cs:L26-63], [src/bflat.Tests/BflatCompilationResult.cs:L9-32]. Assertion failures surface as xUnit test failures through `Assert.Equal` [src/bflat.Tests/BflatCompilationResult.cs:L28], [src/bflat.Tests/BflatCompilationResult.cs:L31].

## Design patterns

- Black-box testing through child processes: the compiler and the produced binary both run as separate processes [src/bflat.Tests/BflatCompilation.cs:L41-47], [src/bflat.Tests/BflatCompilationResult.cs:L11-17].
- Fluent chaining: `Build(...).Run(...)` [src/bflat.Tests/UnitTest1.cs:L11], over a positional record that carries the result from the compile step to the run step [src/bflat.Tests/BflatCompilationResult.cs:L7], [src/bflat.Tests/BflatCompilation.cs:L62].
- Timeout plus process-tree kill on both child processes [src/bflat.Tests/BflatCompilation.cs:L47-52], [src/bflat.Tests/BflatCompilationResult.cs:L17-22].
- Convention-based discovery: the compiler is found at the fixed relative path `layouts/<tuple>/<compiler>` in an ancestor directory, with the layout as the integration contract instead of a project reference [src/bflat.Tests/BflatCompilation.cs:L65-86], [src/bflat.Tests/bflat.Tests.csproj:L1-20] ([ADR-007](../../docs/architecture/arc42.md#adr-007)).

## Known limitations

- The project holds one test [src/bflat.Tests/UnitTest1.cs:L8-12].
- Temporary files are never deleted: the snippet at `<base>.cs` and the binary at `<base><suffix>`, which is the base path itself when the suffix is empty, stay after the run [src/bflat.Tests/BflatCompilation.cs:L23], [src/bflat.Tests/BflatCompilation.cs:L28-38] [`git grep -n Delete 5c2a614 -- src/bflat.Tests`: no match]. Assumption: `Path.GetTempFileName()` also creates an empty file at the base path, which stays as well when the suffix is `.exe` (reason: that is .NET runtime behaviour, not shown in the repository).
- The 30,000 ms limits for the compile and the run are fixed, with no per-test override [src/bflat.Tests/BflatCompilation.cs:L48], [src/bflat.Tests/BflatCompilationResult.cs:L18].
- The workflow does not run the tests in CD mode [.github/workflows/cicd.yml:L117].
- Windows-hosted layouts are never executed in CI, because the only runner is `ubuntu-latest` and `windows-latest` is commented out [.github/workflows/cicd.yml:L18-19] ([TS-12](../../docs/architecture/arc42.md#ts-12)).
- `Run` redirects the binary's standard error but never reads or asserts it [src/bflat.Tests/BflatCompilationResult.cs:L13-14], [src/bflat.Tests/BflatCompilationResult.cs:L24], and the one test asserts neither stream the compiler wrote [src/bflat.Tests/UnitTest1.cs:L11].
- `Build` and `Run` read the redirected streams only after the child process has exited [src/bflat.Tests/BflatCompilation.cs:L47-55], [src/bflat.Tests/BflatCompilationResult.cs:L17-24]. Assumption: a child that writes more output than the pipe buffer holds blocks until the 30,000 ms limit and then fails as `Timed out` (reason: pipe buffering of redirected streams is .NET and operating-system behaviour, not established in the repository).

The remaining risks and technical debt of the codebase are in [arc42 chapter 11](../../docs/architecture/arc42.md#11-risks-and-technical-debt).
