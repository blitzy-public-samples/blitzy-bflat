# arc42 Architecture Documentation: bflat and its projected future state, the bflat build service on AKS

This document is a condensed companion of [arc42.md](arc42.md) in the same arc42 format; it presents the projected future state, the bflat build service on AKS (Proposal), first, and then the as-is bflat system that the proposal wraps.

**Document basis.** Every as-is statement describes the repository at revision `5c2a614db4c525ab973b7fdb6c417fff850963e9` [1], and every statement condenses one of [arc42.md](arc42.md), which holds the full tables, citations and decision records. Labels apply per claim: an observed claim carries a plain-text citation at the deciding statement, for example [src/bflat/PerfWatch.cs:L25], or, for an absence claim, the revision-scoped `git grep` or `git ls-tree` command that finds no match; a Proposal claim says "Proposal", or sits under a heading, caption or diagram marked "(Proposal)"; an assumption is written as `Assumption: <premise> (reason: <reason>)`; and request content is attributed as `(request: <section>)`. The exact texts "Not found in the code; confirm with NYPA", "to be verified with NYPA", "to be defined" and "derived, to be confirmed with NYPA" keep the meanings arc42.md gives them. No project build, package restore, application run or test-suite run was made for either document; some implementation checks separately invoked the C# compiler on individual source files outside the repository.

## 1. Introduction and Goals

![Target architecture at a glance (Proposal)](img/context-view-target.png)

*Basis: Proposal; Z1 upstream services existing (request: target architecture). Proposal: the build agents' "egress only via" edge to Azure Firewall stands for egress that leaves the virtual network, which reaches the existing Z1 upstream services only through the FQDN allowlist; it does not cover the build agents' traffic to the Blob Storage, ACR and Key Vault private endpoints inside the virtual network, which [§7.3](#73-placement-and-exposure) lists as separate paths.*

- **Submission.** Proposal: approved NYPA callers obtain Microsoft Entra ID tokens and call the internal Azure API Management over HTTPS; API Management validates the token and the role, applies a per-caller rate limit ("to be defined") and passes the validated caller identity to a thin .NET 10 submission service that only API Management can reach.
- **One compile per Pod attempt.** Proposal: the service creates one Kubernetes Job per accepted request, and its Pod runs one intended invocation of the unchanged bflat, with no retry; that is not an exactly-once guarantee ([R-32](arc42.md#r-32)).
- **Job steps.** Proposal: an init container stages the source versions named in the submission manifest into `src/` of an `emptyDir`, bflat runs as the main container's entry process and writes into `out/`, and a publish step, whose mechanism is not selected ([R-33](arc42.md#r-33)), copies the publishable files to Blob Storage; bflat itself makes no network or Blob call, and the Job enables timings.
- **Private services and egress.** Proposal: Blob Storage, ACR and Key Vault are reached only through private endpoints, and Azure Firewall carries the build agents' egress to the existing Z1 upstream services through an FQDN allowlist.
- **Bootstrap.** Proposal: approved upstream content, with digests under change control, is held in a mirror in Blob Storage and handed to the unchanged `BuildLayouts`; the mirror job reads its GitHub credential from Key Vault through workload identity, and layout images are pushed to ACR.
- **Design only.** Proposal: every element above is designed but not built ([R-1](arc42.md#r-1) to [R-14](arc42.md#r-14)).

Five of the as-is findings that justify the proposal follow; the findings are observed in code, and the right-hand column is Proposal.

| As-is finding | Evidence | Target response (Proposal) |
| --- | --- | --- |
| `build` writes process-wide `SettingsTunnel` statics for non-DotNet libraries | [src/bflat/BuildCommand.cs:L321-329] | One intended bflat invocation per Pod attempt; duplicate starts are [R-32](arc42.md#r-32) |
| `lld`, `llvm-objcopy` and the launcher re-exec are awaited with no timeout | [src/bflat/BuildCommand.cs:L1031-1032], [src/bflat/Program.cs:L38-39] | Job-wide `activeDeadlineSeconds` ("to be defined") |
| No network endpoint in the checked-in CLI: the root command registers the compile verbs `build` and `build-il` and the `--info` option, the parser adds `-v` and help, and the tracked compiler C# names no listener or socket type | [src/bflat/Program.cs:L46-54], [src/bflat/Program.cs:L81-85], [`git grep -n -w -E "HttpListener\|TcpListener\|UdpClient\|Socket" 5c2a614 -- "src/bflat/*.cs"`: no match] | Submission service behind API Management |
| Release ZIPs download when absent from the cache; no checksum step | [src/bflat/bflat.csproj:L101-121] | Approved mirror with recorded digests |
| GitHub Packages restore needs a GitHub credential, stored in clear text | [BUILDING.md:L5-22], [.github/workflows/cicd.yml:L30-33] | Credential held in Key Vault; its non-persisted supply to NuGet is open ([R-39](arc42.md#r-39)) |

Assumption: the arc42 template referenced by the request was not available to this run; the structure follows the standard arc42 template, with the chapter titles and table column sets the request fixes (reason: no attachment was provided; see [R-21](arc42.md#r-21) and [2]).

### 1.1 Requirements Overview

Assumption: NYPA-BR-01 to NYPA-BR-12 are derived from NYPA's stated future state, not taken from the NYPA BRD text; every row is derived, to be confirmed with NYPA (reason: the NYPA BRD text is not available (request: Derived requirements)). The requirement wording is quoted from the request (request: Derived requirements); the status reasons, target elements and as-is evidence are in [arc42.md §1.1](arc42.md#11-requirements-overview), and the trace to design elements is in [traceability.md](traceability.md).

| Requirement | Status | Label | Trace |
| --- | --- | --- | --- |
| **NYPA-BR-01** bflat MUST run as containerised Linux workloads on AKS instead of as an unzipped archive on workstations and one runner. | Applies as proposed | derived, to be confirmed with NYPA | [arc42.md §1.1](arc42.md#11-requirements-overview); [traceability.md](traceability.md) |
| **NYPA-BR-02** New components MUST be .NET and Azure services; bflat itself is not rewritten. | Applies as proposed | derived, to be confirmed with NYPA | [arc42.md §1.1](arc42.md#11-requirements-overview); [traceability.md](traceability.md) |
| **NYPA-BR-03** Compile capability MUST be reachable through an API gateway or equivalent with authentication, authorisation and rate limiting. | Applies as proposed | derived, to be confirmed with NYPA | [arc42.md §1.1](arc42.md#11-requirements-overview); [traceability.md](traceability.md) |
| **NYPA-BR-04** Connections to the outside world MUST be controlled: inbound only through the gateway, outbound only to an allowlist. | Applies as proposed | derived, to be confirmed with NYPA | [arc42.md §1.1](arc42.md#11-requirements-overview); [traceability.md](traceability.md) |
| **NYPA-BR-05** Identity and secrets MUST NOT use clear-text credentials. | Applies as proposed | derived, to be confirmed with NYPA | [arc42.md §1.1](arc42.md#11-requirements-overview); [traceability.md](traceability.md) |
| **NYPA-BR-06** The solution MUST support a split between Azure Government and commercial Azure regions. | Applies as proposed | derived, to be confirmed with NYPA | [arc42.md §1.1](arc42.md#11-requirements-overview); [traceability.md](traceability.md) |
| **NYPA-BR-07** [Omitted: not delivered, because it would cross the platform boundary.], separate from the bflat workload. | Applies as proposed, in part | derived, to be confirmed with NYPA | [arc42.md §1.1](arc42.md#11-requirements-overview); [traceability.md](traceability.md) |
| **NYPA-BR-08** Compile health and duration MUST be observable. | Applies as proposed | derived, to be confirmed with NYPA | [arc42.md §1.1](arc42.md#11-requirements-overview); [traceability.md](traceability.md) |
| **NYPA-BR-09** Toolchain inputs MUST be verifiable and reproducible. | Applies as proposed | derived, to be confirmed with NYPA | [arc42.md §1.1](arc42.md#11-requirements-overview); [traceability.md](traceability.md) |
| **NYPA-BR-10** Sources, binaries and diagnostics MUST be held in private storage with access scoped to the submitting caller. | Applies as proposed | derived, to be confirmed with NYPA | [arc42.md §1.1](arc42.md#11-requirements-overview); [traceability.md](traceability.md) |
| **NYPA-BR-11** The target MUST be reproducible from code and released through an automated pipeline. | Applies as proposed | derived, to be confirmed with NYPA | [arc42.md §1.1](arc42.md#11-requirements-overview); [traceability.md](traceability.md) |
| **NYPA-BR-12** The design MUST be reviewable against NERC CIP and NIST 800-53 and ready for NYPA QA and a penetration test, without claiming compliance. | Applies as proposed | derived, to be confirmed with NYPA | [arc42.md §1.1](arc42.md#11-requirements-overview); [traceability.md](traceability.md) |

NYPA-BR-03, NYPA-BR-06, NYPA-BR-07, NYPA-BR-10 and NYPA-BR-12 have no counterpart in the repository: Not found in the code; confirm with NYPA.

### 1.2 Quality Goals

The quality goals use the ISO/IEC 25010 characteristics [3], in priority order; the scenarios, measures and implementation labels are in [arc42.md §1.2](arc42.md#12-quality-goals).

1. **Security.** Proposal: an unauthenticated or unauthorised request is rejected before any compile runs ([ADR-014](arc42.md#adr-014) to [ADR-016](arc42.md#adr-016)); at a version's first promotion, a tampered upstream zip is caught only if the NYPA approver's review, or upstream digests or signatures where they exist, reveal it, because whether upstream publishes such material is unconfirmed ([R-28](arc42.md#r-28)); on every later mirror run, a digest mismatch with the approved record blocks promotion, so the content reaches no layout and no compile ([ADR-018](arc42.md#adr-018), [arc42.md §6.5](arc42.md#65-cd-release-flow-proposal)).
2. **Reliability.** A nonzero `lld` exit code passes through as bflat's [src/bflat/BuildCommand.cs:L1036-1037], [src/bflat/BuildCommand.cs:L1068]; after a successful link, only the first `llvm-objcopy` pass can supply a reported `llvm-objcopy` failure, and the results of the later passes are discarded ([TS-1](arc42.md#ts-1)) [src/bflat/BuildCommand.cs:L1044-1064]; Proposal: a hung `lld` or `llvm-objcopy` does not hold capacity indefinitely, and every Job reaches a terminal state under `activeDeadlineSeconds` ("to be defined") with no Job retry ([ADR-011](arc42.md#adr-011)); Jobs that end without a bflat exit carry no `exitCode` ([R-34](arc42.md#r-34)).
3. **Maintainability.** Proposal: a new bflat release is adopted by replacing the layout image, with no service code change ([ADR-012](arc42.md#adr-012)); version selection per request is "to be defined" ([R-38](arc42.md#r-38)).
4. **Portability.** As the project defines it, each layout carries the libraries of the six targets [src/bflat/bflat.csproj:L64-83], extracted into each host's layout [src/bflat/bflat.csproj:L98-99], [src/bflat/bflat.csproj:L159-179], [src/bflat/bflat.csproj:L201-207], and the UEFI ZeroLib builds [src/bflat/bflat.csproj:L227-247]; no released layout was inspected; Proposal: a request for any of the six library targets, or for UEFI x64 or arm64, is compiled on a Linux node pool ([ADR-010](arc42.md#adr-010)).
5. **Performance efficiency.** Proposal: concurrent compiles do not exhaust nodes, with per-Job requests and limits "to be defined" until memory is measured ([R-17](arc42.md#r-17)) and the cluster autoscaler ([ADR-021](arc42.md#adr-021)).

### 1.3 Stakeholders

The stakeholders are the roles the request names (request: documentation request): the NYPA Senior Architect, the NYPA cloud infrastructure team, NYPA QA, NYPA penetration testers, developers and build scripts invoking bflat, the bflat upstream maintainer, who is the sole release actor of the checked-in workflow, whose tag, draft-release and release-asset steps run only for the one account it names [.github/workflows/cicd.yml:L120-219], and the system integrator delivery team; their expectations and primary chapters are in [arc42.md §1.3](arc42.md#13-stakeholders).

Full detail: [arc42.md chapter 1](arc42.md#1-introduction-and-goals).

## 2. Architecture Constraints

All three projects target `net10.0` [src/bflat/bflat.csproj:L6], [src/debloat/debloat.csproj:L5], [src/bflat.Tests/bflat.Tests.csproj:L4], and the compiler depends on three prerelease packages: BFlat.Compiler 10.0.0-rc.1.25527.1 [src/bflat/bflat.csproj:L13], [src/bflat/bflat.csproj:L34], Microsoft.CodeAnalysis.CSharp 5.0.0-2.final [src/bflat/bflat.csproj:L19], [src/bflat/bflat.csproj:L35] and System.CommandLine 2.0.0-beta4.22272.1 [src/bflat/bflat.csproj:L36]. BFlat.Compiler is restored from GitHub Packages, which requires authentication even to read packages: the documented contributor setup uses a GitHub account and a personal access token registered in a local `nuget.config` [BUILDING.md:L5-24], while CI registers the feed with the workflow token [.github/workflows/cicd.yml:L30-33]. The native `build` verb runs only on Windows or Linux hosts on x64 or arm64 [src/bflat/BuildCommand.cs:L170-182], while the `build-il` handler has no such host check [src/bflat/ILBuildCommand.cs:L62-129]; separately, the project declares four compiler hosts, Windows and Linux glibc on x64 and arm64 [src/bflat/bflat.csproj:L45-62]. The repository license is AGPL-3.0 [LICENSE:L1-2]; `src/bflat/ConfigurablePInvokePolicy.cs` [src/bflat/ConfigurablePInvokePolicy.cs:L1-2] and `src/bflat/InstructionSetHelpers.cs` [src/bflat/InstructionSetHelpers.cs:L1-2] carry file-specific .NET Foundation MIT license headers. NYPA's engagement process, in which a BRD goes in, ARC documents come out, and the build is followed by NYPA QA and a penetration test, is a constraint as stated by NYPA (request: documentation request); it is not found in the repository [`git grep -n -i -w -E "nypa|brd" 5c2a614`: no match]. Full detail: [arc42.md chapter 2](arc42.md#2-architecture-constraints).

## 3. Context and Scope

**Basis:** Observed in code; Assumption (nuget.org as a package source); Proposal (the closing pointer of §3.2 only).

This chapter describes the as-is context; the target context is the chapter 1 diagram, which is Proposal.

### 3.1 Business Context

**Basis:** Observed in code.

Developers and build scripts invoke the `bflat` CLI through its `build`, `build-il` and `--info` entry points [src/bflat/Program.cs:L46-54], plus the parser's `-v` and help [src/bflat/Program.cs:L81-85]. For Windows and Linux targets, `build` produces native executables, or native shared libraries that other languages call through FFI [README.md:L32], linked with `/dll` on Windows [src/bflat/BuildCommand.cs:L853-859] or `-shared` on Linux [src/bflat/BuildCommand.cs:L960-969]. For UEFI, it produces a ZeroLib `.efi` application, never a shared library [src/bflat/BuildCommand.cs:L285-288], [src/bflat/BuildCommand.cs:L832-859]; the README allows UEFI only with `--stdlib:zero` [README.md:L28]. The README lists x64 and arm64 glibc Linux, arm64 bionic Linux, x64 and arm64 Windows, and x64 and arm64 UEFI [README.md:L23-28]; the code adds Windows x86 as a cross-target: `--arch` accepts `x86` [src/bflat/BuildCommand.cs:L184-194], the layout declares Windows x86 target libraries [src/bflat/bflat.csproj:L71-73] among its six packaged targets [src/bflat/bflat.csproj:L64-83], and it builds a Windows x86 ZeroLib [src/bflat/bflat.csproj:L242-243]. Users obtain a published release from the Releases tab and unzip it onto `PATH`, or install it with `winget` on Windows [README.md:L36-40]; separately, the checked-in workflow creates only a draft release: in CD mode, with a non-empty `version` input, and only for the one maintainer account it names, it pushes a `v<version>` tag and creates the draft [.github/workflows/cicd.yml:L120-135], then attaches the four host archives and their four symbol archives to it [.github/workflows/cicd.yml:L137-219]. That account is the sole release actor of this workflow [.github/workflows/cicd.yml:L120-219], and no workflow step publishes the draft [`git grep -n -i publish 5c2a614 -- .github/workflows`: no match], so the checked-in workflow does not show how a draft becomes public.

### 3.2 Technical Context

**Basis:** Observed in code; Assumption (nuget.org as a package source); Proposal (closing pointer only).

![As-is technical context: command-line arguments, response files, BFLAT_ environment variables and C# sources enter the bflat process, which reads the layout, spawns lld and llvm-objcopy and writes binaries that run against Win32, libSystem.Native, UEFI firmware or C-ABI callers; package restore and BuildLayouts reach GitHub Packages, GitHub Releases and nuget.org at build time](img/context-view-technical-as-is.png)

*Basis: Observed in code; nuget.org is an assumption. Inputs [src/bflat/Program.cs:L46-85], [src/bflat/CommonOptions.cs:L89-97]; layout [src/bflat/CommonOptions.cs:L99-120], [src/bflat/BuildCommand.cs:L352-406]; child processes [src/bflat/BuildCommand.cs:L1024-1066]; build-time upstream [src/bflat/bflat.csproj:L33-37], [src/bflat/bflat.csproj:L101-121].*

At run time, bflat reads its arguments [src/bflat/Program.cs:L46-85], `@file` response files [src/bflat/bflat.csproj:L220-225], five optional environment variables that relocate or extend the toolchain or enable timings [src/bflat/CommonOptions.cs:L89], [src/bflat/BuildCommand.cs:L355], [src/bflat/BuildCommand.cs:L806], [src/bflat/BuildCommand.cs:L1051], [src/bflat/PerfWatch.cs:L25], the C# sources [src/bflat/CommonOptions.cs:L91-97] and the layout under its home path [src/bflat/CommonOptions.cs:L99-120], [src/bflat/BuildCommand.cs:L352-406], and it runs `lld` and `llvm-objcopy` as synchronous child processes [src/bflat/BuildCommand.cs:L1024-1066]. At build time, package restore reaches GitHub Packages [src/bflat/bflat.csproj:L34], [BUILDING.md:L5-22], [.github/workflows/cicd.yml:L30-33], and `BuildLayouts` downloads 21 pinned ZIPs from GitHub Releases, skipped while the versioned ZIP is cached [src/bflat/bflat.csproj:L14], [src/bflat/bflat.csproj:L17], [src/bflat/bflat.csproj:L85-121], [src/bflat/bflat.csproj:L201-207]. Assumption: build-time NuGet restore of the remaining packages comes from nuget.org (reason: the repository configures only the GitHub Packages source; the remaining packages come from the SDK's default source).

The bflat compiler's tracked C# sources name none of the networking types `HttpClient`, `WebClient`, `Socket`, `TcpClient` or `WebRequest` [`git grep -n -w -E "HttpClient|WebClient|Socket|TcpClient|WebRequest" 5c2a614 -- "src/bflat/*.cs"`: no match]; that bounds the checked-in compiler code, not what the referenced packages do [src/bflat/bflat.csproj:L33-37] or what the programs it starts do: the launcher's re-exec target [src/bflat/Program.cs:L32-42], and the linker and `llvm-objcopy`, whose paths `BFLAT_LD` and `BFLAT_OBJCOPY` can replace [src/bflat/BuildCommand.cs:L806-812], [src/bflat/BuildCommand.cs:L1051-1056]. The compiler's own code works through file paths and child processes [src/bflat/BuildCommand.cs:L1024-1034]. The checked-in CLI has no server or network endpoint: it registers `build`, `build-il` and `--info` [src/bflat/Program.cs:L46-54], plus the parser's `-v` and help [src/bflat/Program.cs:L81-85]. The system has no database, managed data volume or message bus [`git ls-tree -r --name-only 5c2a614`: no service, schema or broker configuration], [`git grep -n -w -E "HttpListener|Kestrel|SqlConnection|DbContext" 5c2a614 -- src`: no match]. HTTP API: none. Not found in the code; confirm with NYPA. Database: none. Not found in the code; confirm with NYPA. Data volume: none. Not found in the code; confirm with NYPA.

Proposal: the target context, with callers, Entra ID, API Management, the cluster and the existing upstream services, is the diagram that opens [chapter 1](#1-introduction-and-goals).

Full detail: [arc42.md chapter 3](arc42.md#3-context-and-scope).

## 4. Solution Strategy

This chapter's basis runs in three steps: the first paragraph is observed in code, the second is Proposal, and the third pairs observed smells with responses labelled Proposal or accepted. bflat fuses the C# front end and the native back end in one process, handing the IL assembly from a `MemoryStream` to the type system without an intermediate file [src/bflat/BuildCommand.cs:L254-257], [src/bflat/BflatTypeSystemContext.cs:L29-46]. It bundles its cross-toolchain in each layout, which `BuildLayouts` assembles from two kinds of input [src/bflat/bflat.csproj:L185-250]: the upstream tool and library archives, pinned to fixed release versions [src/bflat/bflat.csproj:L13-17], 21 distinct ZIPs in aggregate across the four hosts [src/bflat/bflat.csproj:L45-62], [src/bflat/bflat.csproj:L64-83], [src/bflat/bflat.csproj:L85-96], [src/bflat/bflat.csproj:L201-207], with each host's set unpacked into its layout [src/bflat/bflat.csproj:L123-183]; and the locally built files, the layout's own `bflat`, self-compiled from the repository's sources [src/bflat/bflat.csproj:L209-225], and its `zerolib.dll` files, built from `src/zerolib` with `build-il` [src/bflat/bflat.csproj:L234-249]. The layout is the integration contract [src/bflat/CommonOptions.cs:L89], [src/bflat/CommonOptions.cs:L99-120], and the CLI keeps no state between runs: with no file list it compiles every `.cs` file under the current directory [src/bflat/CommonOptions.cs:L91-97]; each compiling run parses every input file into a new compilation, reusing no persisted incremental state [src/bflat/ILBuildCommand.cs:L198-246], and the compiler compares no file timestamps [`git grep -n LastWriteTime 5c2a614 -- "src/bflat/*.cs"`: no match]. Not every run compiles to native code: `--info`, `-v` and help compile nothing [src/bflat/Program.cs:L55-85], and `build-il` ends after writing the IL assembly [src/bflat/ILBuildCommand.cs:L99-128].

Proposal: the target wraps bflat rather than rewriting it; runs one Kubernetes Job per compile; ships two of the four host layouts, the Linux ones `linux-glibc-x64` and `linux-glibc-arm64`, as immutable container images, one per Linux host layout and bflat version, with which Windows and UEFI outputs are cross-compiled and not executed ([R-29](arc42.md#r-29)); puts internal Azure API Management in front as the only entry for API calls; keeps sources, binaries and diagnostics in private Blob Storage scoped to the caller; gives callers Entra ID identities and workloads managed identities through AKS workload identity, so Azure access needs no stored credential, while the mirror job's GitHub credential with package read access remains a stored secret, held in Key Vault and read through workload identity, whose supply to NuGet without a persisted clear-text file stays open ([R-39](arc42.md#r-39)); feeds the unchanged build from an approved mirror with recorded digests; and describes infrastructure as code and a CD flow in design only.

Of the known smells, the god method `Handle` ([TS-30](arc42.md#ts-30)) is accepted, and the ignored return values of the second and third `llvm-objcopy` passes ([TS-1](arc42.md#ts-1)) are accepted here, with the code fix outside this run, while unbounded blocking calls on child processes ([TS-2](arc42.md#ts-2)) are bounded in the Proposal by the Job deadline. Full detail, with every smell and its response: [arc42.md chapter 4](arc42.md#4-solution-strategy).

## 5. Building Block View

**Basis:** Observed in code (§5.1 to §5.3, as-is blocks); Proposal (§5.1 target diagram and block names, §5.2 target paragraph, §5.4, §5.5).

### 5.1 Whitebox Overall System

**Basis:** Observed in code (as-is diagram and block list); Proposal (target diagram and block names).

![As-is level 1 building blocks: the CI/CD workflow runs the layout builder, debloat and the test harness; the layout builder downloads and extracts the upstream archives into each host folder of layouts/, self-compiles the bflat compiler into it and runs build-il over the ZeroLib sources, which supply the zerolib.dll files there; debloat compacts each host's lib/, and the test harness runs the layout compiler; no ProjectReference connects the projects, which integrate through the layouts/ folder](img/building-block-view-level1-as-is.png)

*Basis: Observed in code. No ProjectReference in any tracked file [`git grep -n ProjectReference 5c2a614`: no match]; `LayoutsDirectory` [src/Directory.Build.props:L3]; workflow steps [.github/workflows/cicd.yml:L34-118]; layout builder [src/bflat/bflat.csproj:L185-250], which self-compiles bflat into each host folder [src/bflat/bflat.csproj:L209-225] and builds the ZeroLib sources into its `lib/` and `ref/` folders [src/bflat/bflat.csproj:L234-249]; the test harness looks for the layout compiler [src/bflat.Tests/BflatCompilation.cs:L65-86].*

![Target level 1 building blocks (Proposal): Entra ID, API Management, submission service, compile Job, layout image, build agents, artifact mirror, Blob Storage, Key Vault, Azure Monitor and the network controls, with the existing Z1 upstream services reached only through the firewall](img/building-block-view-level1-target.png)

*Basis: Proposal; Z1 upstream services existing (request: target architecture). The blocks are those of [§5.4](#54-target-building-blocks-proposal).*

The twelve as-is building blocks, each with its location and deciding citation:

- **CLI host** (`src/bflat/Program.cs`, `src/bflat/CommandBase.cs`): root command and verbs [src/bflat/Program.cs:L46-85] and the verb adapter [src/bflat/CommandBase.cs:L21-26].
- **Option catalogue** (`src/bflat/CommonOptions.cs`): shared options [src/bflat/CommonOptions.cs:L26-74] and input, reference and resource discovery [src/bflat/CommonOptions.cs:L91-141].
- **C# front end** (`src/bflat/ILBuildCommand.cs`): `CSharpCompilation` with predefined symbols and output kind [src/bflat/ILBuildCommand.cs:L131-247].
- **Native compilation engine** (`src/bflat/BuildCommand.cs`): type system, policies, optional scanner, RyuJIT object file and exports file [src/bflat/BuildCommand.cs:L333-797].
- **Type-system bridge** (`src/bflat/BflatTypeSystemContext.cs`): in-memory PE registered as the compiled module [src/bflat/BflatTypeSystemContext.cs:L29-46], with an embedded PDB opened only if one is present [src/bflat/BflatTypeSystemContext.cs:L43-45]; `--no-debug-info` emits none [src/bflat/BuildCommand.cs:L250-257].
- **Interop policy** (`src/bflat/ConfigurablePInvokePolicy.cs`): direct versus lazy P/Invoke [src/bflat/ConfigurablePInvokePolicy.cs:L19-79], [src/bflat/ConfigurablePInvokePolicy.cs:L142-171].
- **ISA configurator** (`src/bflat/InstructionSetHelpers.cs`): target-architecture parsing and `-m` instruction-set configuration [src/bflat/InstructionSetHelpers.cs:L20-315].
- **Link and symbol stage** (`src/bflat/BuildCommand.cs`): `lld` command lines [src/bflat/BuildCommand.cs:L800-1038], intermediate cleanup and `.dwo` split [src/bflat/BuildCommand.cs:L1040-1066].
- **ZeroLib** (`src/zerolib/`): GC-less, exception-less `System.*` subset for Windows, Linux and UEFI [src/zerolib/README.md:L1-8].
- **Layout builder** (`src/bflat/bflat.csproj`): download, extraction, self-hosting and ZeroLib builds [src/bflat/bflat.csproj:L98-256].
- **debloat** (`src/debloat/Program.cs`): merges per-architecture assemblies whose normalised bytes are identical [src/debloat/Program.cs:L26-98].
- **Test harness** (`src/bflat.Tests/`): compiles and runs a snippet with a layout compiler [src/bflat.Tests/BflatCompilation.cs:L26-63], [src/bflat.Tests/BflatCompilationResult.cs:L9-32].

Proposal: the eleven target building blocks are API Management, the submission service, the compile Job, the layout image, build agents and self-hosted runners, the artifact mirror, Blob Storage, Key Vault with workload identity, Azure Monitor with Log Analytics, Azure Firewall with network policies and private endpoints, and Entra ID ([§5.4](#54-target-building-blocks-proposal)).

### 5.2 Level 2

**Basis:** Observed in code (as-is paragraph); Proposal (target paragraph).

Inside the compiler process, the CLI host hands the chosen verb to a `CommandBase` handler [src/bflat/CommandBase.cs:L21-26], and the C# front end builds the `CSharpCompilation` [src/bflat/ILBuildCommand.cs:L131-247]. For `build-il`, the front end writes the IL assembly to the output file and the run ends there [src/bflat/ILBuildCommand.cs:L99-128]. For `build`, C# compile errors end the run before native compilation [src/bflat/BuildCommand.cs:L259-271]; otherwise the type-system bridge registers the in-memory PE as the compiled module [src/bflat/BflatTypeSystemContext.cs:L29-46], the native compilation engine writes the object file [src/bflat/BuildCommand.cs:L764-768], and with `-c` the run ends there [src/bflat/BuildCommand.cs:L794-797]; only without `-c` does the link and symbol stage run `lld` and then, for Linux targets with `--separate-symbols` after a successful link, `llvm-objcopy` [src/bflat/BuildCommand.cs:L1036-1066]. `PerfWatch` is the phase timer: a named span prints its line only when `BFLAT_TIMINGS` enables timing and the span reaches `Complete` or `Dispose` [src/bflat/PerfWatch.cs:L25-49]. `Total`, a `using` declaration created after the launcher's symlink re-exec path, prints whenever `Main` returns past that point [src/bflat/Program.cs:L32-100]; the `build` spans are plain locals that only explicit `Complete` calls end [`git grep -n -E "using.*PerfWatch" 5c2a614 -- src/bflat/BuildCommand.cs`: no match], so a phase the run skips, or leaves by an early return or an exception, prints nothing; the `Objcopy` span does not complete when the first pass fails [src/bflat/BuildCommand.cs:L1058-1065] ([TS-31](arc42.md#ts-31)), and `build-il` has no span of its own [`git grep -n PerfWatch 5c2a614 -- src/bflat/ILBuildCommand.cs`: no match].

Proposal: the submission service has endpoints, validation, manifest creation, Job creation and reads through a namespace-scoped Role, status records and artifact listing; a compile Job pod holds the stage init container, bflat as the main container's entry process with its `lld` and `llvm-objcopy` children, the `emptyDir` work root and the publish step ([R-33](arc42.md#r-33)).

### 5.3 Interfaces

**Basis:** Observed in code.

The interfaces that cross module boundaries are the CLI [src/bflat/Program.cs:L46-85], [src/bflat/BuildCommand.cs:L93-132], [src/bflat/ILBuildCommand.cs:L40-60], five optional environment variables [src/bflat/CommonOptions.cs:L89], [src/bflat/BuildCommand.cs:L355], [src/bflat/BuildCommand.cs:L806], [src/bflat/BuildCommand.cs:L1051], [src/bflat/PerfWatch.cs:L25] ([§8.5](#85-configuration)), the layout contract [src/bflat/CommonOptions.cs:L99-120], [src/bflat/BuildCommand.cs:L352-406], the `lld` invocation, whose nonzero exit code passes through as bflat's [src/bflat/BuildCommand.cs:L1037], [src/bflat/BuildCommand.cs:L1068], the `llvm-objcopy` invocation of up to three passes after a successful link, where a nonzero first pass replaces `lld`'s 0 and returns at once, so passes 2 and 3 run only after pass 1 succeeds [src/bflat/BuildCommand.cs:L1044-1064], `jitinterface_<arch>` [src/bflat/InstructionSetHelpers.cs:L78-96], the exports files [src/bflat/BuildCommand.cs:L770-782] and the C ABI of produced binaries [src/bflat/BuildCommand.cs:L839-848]. There is no network API and no OpenAPI document [`git ls-tree -r --name-only 5c2a614`: no OpenAPI document].

### 5.4 Target Building Blocks (Proposal)

**Basis:** Proposal; Assumption (role names).

- **API Management:** Proposal: internal virtual network mode; JWT validation, role checks, the per-caller rate limit ("to be defined"), routing to the submission service and gateway-generated error bodies.
- **Submission service:** Proposal: .NET 10 ASP.NET Core minimal API; request validation, manifest creation, Job creation and reads, status records and artifact listing.
- **Compile Job:** Proposal: one Job per accepted request running the unchanged bflat, with a stage init container, a publish step, a Job-wide deadline ("to be defined") and no retry.
- **Layout image:** Proposal: one image per Linux host layout, `linux-glibc-x64` or `linux-glibc-arm64`, and bflat version, holding that layout, setting `BFLAT_HOME` and invoking bflat through its real binary path; Windows and UEFI outputs are cross-compiled with it and not executed ([R-29](arc42.md#r-29)).
- **Build agents and self-hosted runners:** Proposal: run the mirror job, `BuildLayouts`, `debloat` and the image push, in the build-agents namespace.
- **Artifact mirror:** Proposal: quarantine path, SHA-256 digests recorded under change control, and approved ZIPs and packages held in Blob Storage.
- **Blob Storage:** Proposal: versioned inputs, outputs, manifests, status records and the mirror, reached only through private endpoints.
- **Key Vault with workload identity:** Proposal: holds the GitHub credential with package read access; workloads read secrets through workload identity, with no clear text at rest.
- **Azure Monitor with Log Analytics:** Proposal: container logs, phase-line duration metrics and design-level alert rules.
- **Azure Firewall with network policies and private endpoints:** Proposal: FQDN egress allowlist for build agents, pod isolation by network policy, and private endpoints for Blob Storage, ACR and Key Vault.
- **Entra ID:** Proposal: caller tokens for the NYPA tenant. Assumption: the roles are named `compile.submit` and `compile.read` (reason: the request names them as assumptions for NYPA to confirm (request: Proposed submission API contract)).

### 5.5 Proposed Submission API Contract (Proposal)

**Basis:** Proposal (request: Proposed submission API contract).

Proposal: not built; no OpenAPI document is exported. The contract has three endpoints under the base path `/v1`: `POST /v1/compile-jobs` submits a compile, `GET /v1/compile-jobs/{jobId}` reads its status, and `GET /v1/compile-jobs/{jobId}/artifacts` lists its artifacts. The contract is reproduced verbatim, with its shared rules, request fields, responses and error cases, only in [arc42.md §5.5](arc42.md#55-proposed-submission-api-contract-proposal).

Full detail: [arc42.md chapter 5](arc42.md#5-building-block-view).

## 6. Runtime View

**Basis:** Observed in code (§6.1 to §6.3, and the as-is hand-off point of §6.5); Proposal (§6.4, §6.5).

### 6.1 bflat build

**Basis:** Observed in code.

`bflat build` resolves options and inputs [src/bflat/CommonOptions.cs:L91-141], has Roslyn emit the IL assembly into a `MemoryStream` and returns 1 on compile errors [src/bflat/BuildCommand.cs:L250-271], hands the module to the type system through an anonymous memory-mapped file [src/bflat/BflatTypeSystemContext.cs:L29-46], runs the IL scanner only when optimizing [src/bflat/BuildCommand.cs:L622-667], and writes the object file [src/bflat/BuildCommand.cs:L749-768] and, only for shared libraries, the exports file [src/bflat/BuildCommand.cs:L770-782]. With `-c` it returns 0 and keeps the intermediates [src/bflat/BuildCommand.cs:L794-797]; otherwise it runs `lld` [src/bflat/BuildCommand.cs:L1036-1038], deletes the intermediates best-effort [src/bflat/BuildCommand.cs:L1040-1042] and, only after `lld` returns 0, for Linux targets with `--separate-symbols`, runs `llvm-objcopy` [src/bflat/BuildCommand.cs:L1044-1058]: pass 1 sets the exit code, and a non-zero code is returned at once, without passes 2 and 3 [src/bflat/BuildCommand.cs:L1059-1060]; otherwise passes 2 and 3 run and their codes are discarded [src/bflat/BuildCommand.cs:L1061-1064] ([TS-1](arc42.md#ts-1)). The invoker therefore receives `lld`'s code when it is non-zero or when the split does not apply, and otherwise pass 1's code, which is 0 at the final return [src/bflat/BuildCommand.cs:L1068].

### 6.2 Layout Bootstrap

**Basis:** Observed in code; Assumption (the list semantics of MSBuild `Exists`).

A developer runs `dotnet build src/bflat/bflat.csproj -t:BuildLayouts` [BUILDING.md:L43], and the GitHub Actions workflow runs the same target with `-c:Release` in both CI and CD modes, in CD mode also setting `Version` [.github/workflows/cicd.yml:L34-39]; `BuildLayouts` depends on the SDK `Build` [src/bflat/bflat.csproj:L188] and then, per host [src/bflat/bflat.csproj:L185-207], tests each download family's whole versioned ZIP list separately, the runtime artifacts [src/bflat/bflat.csproj:L103] and the blobs [src/bflat/bflat.csproj:L114], extracts behind semaphores [src/bflat/bflat.csproj:L123-183], compiles bflat with itself through `runbflat.rsp` [src/bflat/bflat.csproj:L209-225] and builds ZeroLib with eight `build-il` runs [src/bflat/bflat.csproj:L227-249]. Assumption: a family's downloads are skipped only when all its ZIPs are cached, and a family with any ZIP missing runs its download target (reason: the list semantics of MSBuild `Exists` is not in the repository). Only in the workflow, in both CI and CD modes, `debloat`, the symbol split and the archives follow [.github/workflows/cicd.yml:L40-74], with the release license copied into each layout in CD mode only [.github/workflows/cicd.yml:L58-64]. Separately, the outer `BuildLayouts` semaphore is declared but never created, so MSBuild never skips the target as up to date on it ([TS-5](arc42.md#ts-5)).

### 6.3 Link Failure with Exit-Code Passthrough

**Basis:** Observed in code.

bflat starts `lld` and waits with no timeout [src/bflat/BuildCommand.cs:L1024-1037]; when `lld` returns a non-zero code, bflat attempts to delete the object file and the exports file, ignoring any failure [src/bflat/BuildCommand.cs:L1040-1042], skips `llvm-objcopy`, whose condition requires an exit code of 0 [src/bflat/BuildCommand.cs:L1044-1046], and returns `lld`'s code unchanged to the invoker [src/bflat/BuildCommand.cs:L1068].

### 6.4 Compile Job Lifecycle on AKS (Proposal)

**Basis:** Proposal (Kubernetes Job semantics cited to [6]).

![Target sequence of the compile Job lifecycle (Proposal): gateway rejections 401, 403 and 429; service rejections 400, 403, 413 and 503; admission with a manifest and 202 Queued; staging, bflat and publication branches ending TimedOut, Failed or Succeeded; the terminal record written before the Job is deleted; caller-scoped status and artifact reads](img/sequence-job-lifecycle-target.png)

*Basis: Proposal (request: Proposed submission API contract); state precedence and rules as in [arc42.md §6.4](arc42.md#64-compile-job-lifecycle-on-aks-proposal); Kubernetes Job semantics [6].*

Proposal: the service creates one Kubernetes Job per accepted request, with `backoffLimit` 0 and restart policy `Never`, so a failure is not retried, and `activeDeadlineSeconds` ("to be defined") bounds the whole Job from Job start [6]; Kubernetes can occasionally start a Job's program twice even so [6] ([R-32](arc42.md#r-32)). When the deadline is reached, Kubernetes terminates the Job's running Pods and starts no further Pod attempt, whatever retry budget `backoffLimit` leaves, because the deadline takes precedence over `backoffLimit` [6]. Proposal: the layout image sets `BFLAT_HOME` and the Job enables timings in the bflat container's environment, and the caller sets neither; an init container stages exactly the manifest's blob versions into `src/`, bflat writes into `out/`, and a publish step, whose mechanism is not selected ([R-33](arc42.md#r-33)), copies the publishable files to Blob Storage.

Proposal: the contract states are `Queued`, `Running`, `Succeeded`, `Failed` and `TimedOut`, and the service derives them with the first matching case winning: `TimedOut` when the Job has a `Failed` condition with reason `DeadlineExceeded` [6]; `Failed` when bflat exited non-zero, when bflat exited 0 and publication failed, or when the pod failed before bflat started or the bflat container was terminated without a process exit; `Succeeded` when bflat exited 0 and publication completed; `Running` when bflat has started and no case above applies; and `Queued` while the Job exists and bflat has not started. Proposal: `exitCode` is reported only when the bflat container ended by process exit and is omitted where bflat did not exit, and `startedAt` is omitted when bflat never started ([R-34](arc42.md#r-34)); the service writes the terminal status record before it deletes the Job ([R-37](arc42.md#r-37)).

### 6.5 CD Release Flow (Proposal)

**Basis:** Proposal; Observed in code (the as-is hand-off points).

Proposal: a mirror job on a build agent reads the GitHub credential from Key Vault through workload identity, fetches the dependency closure and the 21 release ZIPs [src/bflat/bflat.csproj:L85-96], [src/bflat/bflat.csproj:L201-207] through the Azure Firewall FQDN allowlist into a quarantine path, and the first promotion of a version is authorised by a NYPA approver who reviews the quarantined content and records its SHA-256 digests under change control ([R-28](arc42.md#r-28)); how the credential reaches NuGet without a persisted clear-text file is not selected ([R-39](arc42.md#r-39)). Proposal: every later mirror run recomputes the digests and blocks promotion on a mismatch. Proposal: before `BuildLayouts`, the agent copies the approved ZIPs into the versioned `DownloadCachePath` file names and re-verifies each against its approved digest. The download targets run only when those files are absent [src/bflat/bflat.csproj:L101-121]; Proposal: with the approved files in place, the unchanged `BuildLayouts` makes no upstream download. Proposal: restore uses an agent-side NuGet configuration, outside the repository, whose only source is a local folder holding the approved package closure, re-verified the same way, and each build runs with a package cache and an extraction and output workspace that are isolated to it and either empty at its start or verified against the approved digests, so that only approved inputs can satisfy restore and extraction even where caches already exist ([arc42.md §6.5](arc42.md#65-cd-release-flow-proposal)). `BuildLayouts` builds a layout for each of the four hosts [src/bflat/bflat.csproj:L45-62], [src/bflat/bflat.csproj:L201-207]. Proposal: `debloat` follows, then the push to ACR of one layout image per Linux host layout, `linux-glibc-x64` and `linux-glibc-arm64`, and bflat version; Windows and UEFI outputs are cross-compiled with these images and not executed ([R-29](arc42.md#r-29)).

Full detail: [arc42.md chapter 6](arc42.md#6-runtime-view).

## 7. Deployment View

**Basis:** Observed in code (§7.1, the bflat CLI of §7.3); Proposal (§7.2, §7.3, §7.4).

### 7.1 As-Is Deployment

**Basis:** Observed in code; Assumption (the default layout root of an unzipped binary).

On a workstation, bflat is installed by unzipping a release archive and adding its root to `PATH`, or on Windows through `winget` [README.md:L36-40]; each host archive packs that host's whole layout directory [.github/workflows/cicd.yml:L65-74], and the binary reads its layout from `BFLAT_HOME` when set, else from `AppContext.BaseDirectory` [src/bflat/CommonOptions.cs:L89]. Assumption: for an unzipped binary, `AppContext.BaseDirectory` is the archive root where the binary sits, so with `BFLAT_HOME` unset it finds its layout beside itself (reason: the value of `AppContext.BaseDirectory` for a native executable is .NET runtime behaviour, not in the repository). The build runs as one job on a GitHub-hosted `ubuntu-latest` runner [.github/workflows/cicd.yml:L13-20] that builds, debloats and archives the layouts and uploads the archives as workflow artifacts [.github/workflows/cicd.yml:L34-114], and runs the tests in CI mode only [.github/workflows/cicd.yml:L116-118]. Its release steps run only in CD mode with a non-empty `version` input and only when the actor is the one maintainer account their guards name [.github/workflows/cicd.yml:L121], [.github/workflows/cicd.yml:L126]: it pushes a `v<version>` tag [.github/workflows/cicd.yml:L120-124], creates a draft release for that tag [.github/workflows/cicd.yml:L125-135] and attaches the four host and four symbol archives to the draft, each upload under the same guard [.github/workflows/cicd.yml:L137-219].

### 7.2 Target Deployment on AKS (Proposal)

**Basis:** Proposal; Z1 upstream services existing.

![Target deployment (Proposal): inside the NYPA Azure virtual network, internal API Management fronts an AKS cluster with a system node pool, Linux x64 and arm64 node pools and the submission, compile-jobs and build-agents namespaces; ACR, Blob Storage and Key Vault sit behind private endpoints, Azure Firewall carries the build agents' egress to the existing Z1 upstream, and Azure Monitor collects container output; a generic delivery-platform block stands apart from the bflat workload](img/deployment-view-target.png)

*Basis: Proposal; Z1 upstream services existing. The delivery-platform block is generic and separate from the bflat workload.*

Proposal: the bflat workload runs in one NYPA Azure virtual network, with internal API Management as the only entry for API calls and an AKS cluster with a system node pool, Linux x64 and Linux arm64 node pools, and the namespaces `submission`, `compile-jobs` and `build-agents`. Proposal: ACR Premium, Blob Storage and Key Vault are reached only through private endpoints with private DNS zones, Azure Firewall carries the build agents' egress to the existing Z1 upstream services through an FQDN allowlist, the node log agent sends container output to Azure Monitor and Log Analytics, and Entra ID issues the caller tokens. Proposal: ZeroLib and the UEFI target are output targets of the compile Jobs, not part of the hosting ([§8.6](#86-zerolib-fail-fast-model)).

Proposal: the deployment view shows one further element, the generic block "Delivery platform (separate from the bflat workload)". [Omitted: not delivered, because it would cross the platform boundary.]

### 7.3 Placement and Exposure

**Basis:** Observed in code (bflat CLI); Proposal (every other element).

The bflat CLI runs on a workstation or a CI runner and has no listener [src/bflat/Program.cs:L46-54]. Proposal: approved callers obtain Microsoft Entra ID tokens and call the internal API Management over HTTPS, the only inbound path for compile API calls, which forwards the validated caller identity to the submission service only; how callers write their sources to their own input path is unresolved ([R-35](arc42.md#r-35), [R-36](arc42.md#r-36)); the submission service accepts inbound traffic only from API Management's subnet; compile Job pods and build agents have no inbound path; compile Job pod egress goes only to cluster DNS, the Entra ID token endpoint and the Blob private endpoint, and build-agent egress goes through Azure Firewall to the allowlisted upstream hosts ([R-40](arc42.md#r-40)); and callers read their own output path through the Blob private endpoint only if NYPA accepts it ([R-35](arc42.md#r-35)). Proposal: none of these paths claims that reachability, name resolution or any Azure Government capability has been verified.

### 7.4 Azure Government Placement (Proposal)

**Basis:** Proposal.

Proposal: AKS, ACR Premium, Blob Storage, Key Vault, API Management, Entra ID, Azure Monitor and Log Analytics, Azure Firewall and private endpoints (Private Link) each have a proposed role, and every placement and availability entry reads "to be verified with NYPA".

Azure Government services: Not found in the code; confirm with NYPA.

Full detail: [arc42.md chapter 7](arc42.md#7-deployment-view).

## 8. Cross-cutting Concepts

**Basis:** Observed in code (as-is concepts); Proposal (target concepts); Assumption (external behaviour cited to References).

### 8.1 Security

**Basis:** Observed in code (zones Z1 to Z4, credentials as-is); Assumption (the zone trust model, nuget.org as a restore source, loader behaviour); Proposal (target zones, credentials target, control mapping).

![Target security zones (Proposal): callers enter only through Entra ID and API Management; the submission service, the compile Job pods (Z3) and the build agents (Z2) run in separate namespaces; image pulls and log collection are node-level paths; Z1 upstream is reachable only from the build agents through the firewall allowlist; Z4 stays outside the cluster; the caller Blob read path is conditional](img/security-zones-target.png)

*Basis: Proposal; Z1 existing; Z4 unchanged. Paths and identities as in [arc42.md §7.3](arc42.md#73-placement-and-exposure).*

- **Z1 GitHub-hosted services.** The upstream services: the GitHub Packages feed [BUILDING.md:L5-22], [.github/workflows/cicd.yml:L30-33], the Releases of `bflattened/runtime` and `bflattened/blobs` [src/bflat/bflat.csproj:L12-17], nuget.org, and Actions artifact storage and the Releases API, which receive the workflow's uploads [.github/workflows/cicd.yml:L75-114], [.github/workflows/cicd.yml:L120-219]. Assumption: nuget.org is a restore source, placed here by the specification's grouping rather than by GitHub hosting (reason: no package source configuration is checked in [`git ls-tree -r --name-only 5c2a614`: no NuGet.config]). Observed for the release ZIPs only: version tags fixed in the project file and no checksum step [src/bflat/bflat.csproj:L12-17], [src/bflat/bflat.csproj:L101-121]; package versions are fixed by the package references [src/bflat/bflat.csproj:L33-37]. Assumption: the release ZIPs are trusted through TLS and their pinned version tags (reason: the technical specification's zone model, [arc42.md §8.1](arc42.md#81-security)). Proposal: reachable only from the build agents through the FQDN allowlist.
- **Z2 Build host.** A contributor machine or the `ubuntu-latest` runner [BUILDING.md:L7-24], [.github/workflows/cicd.yml:L18], holding the NuGet configuration with a clear-text credential [BUILDING.md:L15-22], [.github/workflows/cicd.yml:L33], the download cache at `DownloadCachePath`, a default rather than a fixed path [src/bflat/bflat.csproj:L42], and `layouts/` [src/Directory.Build.props:L3], [src/bflat/bflat.csproj:L192-207]. Assumption: whoever controls the host controls every layout it builds (reason: the technical specification's zone model, [arc42.md §8.1](arc42.md#81-security)). Proposal: becomes the `build-agents` namespace with workload identity.
- **Z3 Compiler workstation.** The bflat process, its layout (`ref/`, `lib/`, `bin/`) [src/bflat/CommonOptions.cs:L89-120], [src/bflat/BuildCommand.cs:L352-406], the `BFLAT_*` variables [src/bflat/BuildCommand.cs:L806-812], [src/bflat/BuildCommand.cs:L1051-1056], [src/bflat/PerfWatch.cs:L25], the sources and the outputs [src/bflat/CommonOptions.cs:L76-97]. Assumption: layout, environment and command line are fully trusted, and bflat has the invoking user's privileges (reason: the technical specification's zone model, [arc42.md §8.1](arc42.md#81-security)). Proposal: becomes the compile Job pods, with no inbound path, pod egress only to cluster DNS, the Entra ID token endpoint and the Blob private endpoint, `BFLAT_HOME` fixed in the image and no caller-set environment.
- **Z4 Target execution.** The produced executable, shared library or `.efi` image, the OS loader, libraries in the executable's directory and UEFI firmware. No zone-wide protection: the hardening and run-path arguments are Linux-only linker arguments [src/bflat/BuildCommand.cs:L911], [src/bflat/BuildCommand.cs:L958], [src/bflat/BuildCommand.cs:L970-976], and Windows and UEFI images take a separate link branch [src/bflat/BuildCommand.cs:L818-898]. Assumption: on Linux the loader resolves `$ORIGIN` to the binary's own directory, so libraries beside it are found (reason: loader behaviour lies outside the repository and is not verified by this run). Proposal: unchanged and outside the cluster.

As-is, the contributor setup stores a GitHub personal access token under the `ClearTextPassword` key of an untracked `nuget.config` [BUILDING.md:L15-24], and the workflow registers `secrets.GITHUB_TOKEN` with `--store-password-in-clear-text` [.github/workflows/cicd.yml:L33]. Proposal: callers use Entra ID tokens, workloads use workload identity, and the one remaining GitHub credential is held in Key Vault ([R-39](arc42.md#r-39)); credentials are named here, never valued.

Proposal: the control mapping relates NIST SP 800-53 AC-3, AC-4, AU-2, AU-12, CM-2, CM-3, CM-7, IA-2, IA-5, SC-7, SC-8, SC-28, SI-7, SR-3 and SR-4 [4] and NERC CIP-005, CIP-007, CIP-010, CIP-011 and CIP-013 [5] to concrete design elements; every mapping says "supports" and nothing stronger, and every as-is entry reads "Not found in the code; confirm with NYPA". Applicability of each control to this system is to be confirmed with NYPA. This mapping does not claim compliance with NERC CIP, NIST SP 800-53 or FedRAMP.

### 8.2 Error Handling and Exit Codes

**Basis:** Observed in code (process exit codes); Proposal (Job terminal reasons and contract states); Assumption (container termination reason).

bflat returns 0 on success or with `-c`; 1 for Roslyn errors, for a missing library directory, or for an exception caught around `parser.Invoke` in release builds; a nonzero `lld` code, passed through, so a failed link always returns the linker's code; after a successful link, for `--separate-symbols` on a target other than Windows or UEFI, the first `llvm-objcopy` pass's code, which replaces the 0 and is returned at once when nonzero, while the codes of passes 2 and 3 never reach the returned value ([TS-1](arc42.md#ts-1)); the launcher's child code after a symlinked launch; and the codes the System.CommandLine parser defines [src/bflat/BuildCommand.cs:L259-271], [src/bflat/BuildCommand.cs:L390-394], [src/bflat/BuildCommand.cs:L794-797], [src/bflat/BuildCommand.cs:L1036-1068], [src/bflat/Program.cs:L32-42], [src/bflat/Program.cs:L81-100]. Proposal: Job terminal reasons are kept apart from bflat exit codes: an expired deadline is a `Failed` Job condition with reason `DeadlineExceeded` [6], and a termination without a process exit is read from the bflat container's state, not from a Job condition or Pod reason; neither is a bflat exit code, and neither is ever reported as one. Assumption: Kubernetes records an out-of-memory kill of the bflat container as that container's termination reason `OOMKilled` (reason: Kubernetes container-state behaviour that this run did not verify). Proposal: the contract states follow the state precedence of [§6.4](#64-compile-job-lifecycle-on-aks-proposal).

### 8.3 Observability

**Basis:** Observed in code (as-is); Proposal (target).

The `PerfWatch` phases run from `Total` [src/bflat/Program.cs:L44] to `Objcopy` [src/bflat/BuildCommand.cs:L1058]; a phase prints `<name>: <elapsed>` on stdout only when `BFLAT_TIMINGS` enables timing and its span reaches `Complete`, directly or through `Dispose` [src/bflat/PerfWatch.cs:L25-49]. `Total` is a `using` declaration, so it prints whenever `Main` returns after the launcher's symlink re-exec path, whatever the exit code [src/bflat/Program.cs:L32-100]; the `BuildCommand` spans are plain locals that only explicit `Complete` calls end [`git grep -n -E "using.*PerfWatch" 5c2a614 -- src/bflat/BuildCommand.cs`: no match], so an early return or an exception leaves such a span unprinted although its phase started, and `Objcopy` prints nothing when pass 1 fails ([TS-31](arc42.md#ts-31)) [src/bflat/BuildCommand.cs:L1058-1065]. Stdout also carries the native compiler's logger, which writes to `Console.Out` [src/bflat/BuildCommand.cs:L217-219]; stderr carries the Roslyn error diagnostics of a failed emit [src/bflat/BuildCommand.cs:L259-268], [src/bflat/ILBuildCommand.cs:L107-116], the missing library directory message [src/bflat/BuildCommand.cs:L390-393] and the release-build error report [src/bflat/Program.cs:L94-98]. Proposal: the Job enables timings, container logs reach Azure Monitor and Log Analytics through the cluster's node agent, the phase lines are parsed into duration metrics, and health is reported on three separate signals, namely the bflat exit code from the main container, the Job terminal reason and log-based alerts, with alert thresholds "to be defined".

### 8.4 Determinism

**Basis:** Observed in code; Assumption (Roslyn path recording and the effect of determinism on `debloat` matches); Proposal (fixed Job work path).

`--deterministic` adds `/Brepro` to PE and EFI links [src/bflat/BuildCommand.cs:L818-825], and the `build` path always uses a deterministic Roslyn compilation [src/bflat/ILBuildCommand.cs:L162]. `debloat` neither requires nor checks deterministic inputs [`git grep -n -i determin 5c2a614 -- src/debloat`: no match]: it merges a same-named assembly into the parent directory [src/debloat/Program.cs:L66-79] only when every child directory not skipped as Windows x86 holds it and all copies are byte-equal [src/debloat/Program.cs:L33-64] once the COFF timestamp, the first occurrence of the MVID and the debug directory and its data are cleared [src/debloat/Program.cs:L84-98]. Assumption: deterministic builds help same-named assemblies match after this normalisation, which is the sense in which `debloat` relies on them (reason: the normalisation clears only those fields, so any other build-to-build difference prevents a merge). Unrooted input paths are made absolute against the current directory, while rooted paths pass unchanged [src/bflat/ILBuildCommand.cs:L206-209]; debug information is embedded unless `--no-debug-info` is given [src/bflat/BuildCommand.cs:L250-252], [src/bflat/ILBuildCommand.cs:L86-88]. Assumption: Roslyn records each syntax tree's path in that debug information (reason: compiler behaviour is defined outside the repository), which limits reproducibility across directories ([TS-20](arc42.md#ts-20)). Proposal: every Job uses the same fixed work-directory path.

### 8.5 Configuration

**Basis:** Observed in code; Proposal (target environment rule).

Settings are named with their kind and declaring or reading location, never with a value: the environment variables `BFLAT_HOME` [src/bflat/CommonOptions.cs:L89], `BFLAT_LIB` [src/bflat/BuildCommand.cs:L355-395], `BFLAT_LD` [src/bflat/BuildCommand.cs:L806-812], `BFLAT_OBJCOPY` [src/bflat/BuildCommand.cs:L1051-1056] and `BFLAT_TIMINGS` [src/bflat/PerfWatch.cs:L25]; the MSBuild properties and items declared in `src/bflat/bflat.csproj` [src/bflat/bflat.csproj:L4-10], [src/bflat/bflat.csproj:L12-20], [src/bflat/bflat.csproj:L39-43], [src/bflat/bflat.csproj:L45-96]; `LayoutsDirectory` [src/Directory.Build.props:L3]; and the workflow keys [.github/workflows/cicd.yml:L8-20], [.github/workflows/cicd.yml:L33]. Proposal: `BFLAT_HOME` is fixed in the image, and callers cannot set environment variables, because the contract has no such field ([§5.5](#55-proposed-submission-api-contract-proposal)).

### 8.6 ZeroLib Fail-Fast Model

**Basis:** Observed in code.

ZeroLib and the UEFI target define the freestanding programs bflat produces; they are not bflat's hosting model, which is the bflat process and its layout [src/bflat/CommonOptions.cs:L89], [src/zerolib/README.md:L1-8]. ZeroLib has no exception handling [samples/Snake/README.md:L5]; its runtime and interop helpers call `Environment.FailFast` instead at specific triggers: the throw helpers [src/zerolib/Internal/Stubs.cs:L49-54], `RhpFallbackFailFast` [src/zerolib/Internal/Stubs.cs:L75-76], a negative array count [src/zerolib/Internal/Stubs.cs:L89-90], an array-store type mismatch [src/zerolib/Internal/Stubs.cs:L113-114], a failed allocation [src/zerolib/Internal/Stubs.cs:L155-156] and a failed lazy library or symbol binding [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L48-49], [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L64-65]. Not every failure fails fast: on UEFI, `KeyAvailable` returns false and `ReadKey` returns `default` when `ReadKeyStroke` reports a nonzero status [src/zerolib/System/Console.Efi.cs:L50-66], [src/zerolib/System/Console.Efi.cs:L68-84], without calling `FailFast`. Nothing is ever freed: "We don't have a GC. This is all memory leaks." [src/zerolib/README.md:L6].

Full detail: [arc42.md chapter 8](arc42.md#8-cross-cutting-concepts).

## 9. Architecture Decisions

**Basis:** Observed in code and reconstructed decisions (ADR-001 to ADR-009); Proposal (ADR-010 to ADR-024).

ADR-001 to ADR-009 are reconstructed decisions (technical specification §5.3.7); the repository holds no ADR file [`git ls-tree -r --name-only 5c2a614`: no ADR or decision file].

- [ADR-001](arc42.md#adr-001) Fused compiler (reconstructed)
- [ADR-002](arc42.md#adr-002) Bundled cross-toolchain (reconstructed)
- [ADR-003](arc42.md#adr-003) Self-hosting (reconstructed)
- [ADR-004](arc42.md#adr-004) ZeroLib (reconstructed)
- [ADR-005](arc42.md#adr-005) Size-first defaults (reconstructed)
- [ADR-006](arc42.md#adr-006) Runtime fork via GitHub (reconstructed)
- [ADR-007](arc42.md#adr-007) Layout as integration contract (reconstructed)
- [ADR-008](arc42.md#adr-008) Stateless CLI (reconstructed)
- [ADR-009](arc42.md#adr-009) Prerelease CLI library (reconstructed)

Proposal: ADR-010 to ADR-024 take their decisions and alternatives from the request's technology stack assumptions (request: Technology stack assumptions), and every version or limit the request does not give reads "to be defined".

- [ADR-010](arc42.md#adr-010) Orchestration (Proposal)
- [ADR-011](arc42.md#adr-011) Compile execution (Proposal)
- [ADR-012](arc42.md#adr-012) Node OS and image base (Proposal)
- [ADR-013](arc42.md#adr-013) Submission service (Proposal)
- [ADR-014](arc42.md#adr-014) Gateway (Proposal)
- [ADR-015](arc42.md#adr-015) Caller identity (Proposal)
- [ADR-016](arc42.md#adr-016) Workload identity and secrets (Proposal)
- [ADR-017](arc42.md#adr-017) Storage (Proposal)
- [ADR-018](arc42.md#adr-018) Registry and mirror (Proposal)
- [ADR-019](arc42.md#adr-019) Network (Proposal)
- [ADR-020](arc42.md#adr-020) Observability (Proposal)
- [ADR-021](arc42.md#adr-021) Scaling (Proposal)
- [ADR-022](arc42.md#adr-022) Infrastructure as code (Proposal)
- [ADR-023](arc42.md#adr-023) CI/CD (Proposal)
- [ADR-024](arc42.md#adr-024) Azure Government split (Proposal)

Full detail, with each decision, considered alternative and consequence: [arc42.md chapter 9](arc42.md#9-architecture-decisions).

## 10. Quality Requirements

Measures come only from the repository, at their citations, or read "to be defined"; QS-07 to QS-14 are Proposal scenarios for the unbuilt target.

- **QS-01, QS-02.** The harness test compiles a hello program and runs the produced binary, expecting `Hello` and a newline [src/bflat.Tests/UnitTest1.cs:L11]. The harness accepts the compile only with exit code 0, otherwise it throws with bflat's stdout and stderr [src/bflat.Tests/BflatCompilation.cs:L54-60]; the run must give the expected stdout and exit code 0 [src/bflat.Tests/BflatCompilationResult.cs:L24-31]. The 30,000 ms limit bounds each child-process wait, not the whole operation: if bflat or the binary has not exited by then, the harness kills that process tree and throws [src/bflat.Tests/BflatCompilation.cs:L48-52], [src/bflat.Tests/BflatCompilationResult.cs:L18-22].
- **QS-03 to QS-05.** The size figures are the READMEs' own statements, not bounds measured in this run: default builds are 1–2 MB "even for the simplest apps" [README.md:L62]; with the four size flags [README.md:L69] the README expects useful programs to fit under 1 MB, gives 708 kB for its example program on Windows "at the time of writing", and about 300 kB only after also adding `-Os --no-pie --separate-symbols` and compressing with a tool such as UPX [README.md:L107]; a `--stdlib:zero` build of the Snake sample is 10–50 kB depending on the platform, as the sample README states [samples/Snake/README.md:L19].
- **QS-06.** When `lld` fails, bflat returns an exit code identical to `lld`'s and attempts to delete the intermediates [src/bflat/BuildCommand.cs:L1036-1042], [src/bflat/BuildCommand.cs:L1068].
- **QS-07 to QS-10 (Proposal).** When a child process of bflat, `lld` or `llvm-objcopy`, which bflat awaits with no timeout [src/bflat/BuildCommand.cs:L1031-1032], hangs inside a Job so that bflat is still running when the deadline expires, the Job ends `TimedOut` with no `exitCode` (`activeDeadlineSeconds` "to be defined"); a deadline reached during publication, after bflat exited, is outside this scenario and keeps bflat's exit code ([§6.4](arc42.md#64-compile-job-lifecycle-on-aks-proposal), [R-33](arc42.md#r-33)). A caller over its rate limit on `POST /v1/compile-jobs`, the endpoint whose contract row lists 429 (request: Proposed submission API contract), gets 429 with `Retry-After` and the contract error body (rate limit "to be defined"); whether and how GET requests are limited is unresolved ([R-34](arc42.md#r-34)). Admitted work beyond cluster capacity (maximum concurrent Jobs and queue wait "to be defined") stays `Queued` through scheduling, image pull and staging until bflat starts, unless a terminal outcome before bflat starts takes precedence, such as an expired deadline, which gives `TimedOut` without `exitCode`; a Job the cluster cannot create gives 503 ("to be defined").
- **QS-11 to QS-14 (Proposal).** In the Proposal, a compile of a representative program completes its Job, with memory per compile and Job duration "to be defined"; an upstream ZIP or package that mismatches its recorded checksum stops promotion and raises an alert ("to be defined"); a request without a valid token or role, or for another caller's Job, gets 401, 403 or 404 (latency "to be defined"); sources larger than the limit get 413 (size limit "to be defined").

Full detail: [arc42.md chapter 10](arc42.md#10-quality-requirements).

## 11. Risks and Technical Debt

arc42.md records 47 debt rows, [TS-1](arc42.md#ts-1) to [TS-47](arc42.md#ts-47), from the six named defects, the technical specification's gap inventory and this documentation run's own observations, and 45 risk rows, [R-1](arc42.md#r-1) to [R-45](arc42.md#r-45), covering every unbuilt Proposal element, the unmeasured quantities and the open items, among them [R-41](arc42.md#r-41) to [R-45](arc42.md#r-45) for the five acceptance checks that failed ([acceptance report](acceptance-report.md)). The six named defects come first: the discarded exit codes of `llvm-objcopy` passes 2 and 3 ([TS-1](arc42.md#ts-1)) [src/bflat/BuildCommand.cs:L1059-1064]; no child-process timeouts ([TS-2](arc42.md#ts-2)) [src/bflat/BuildCommand.cs:L1031-1032], [src/bflat/Program.cs:L38-39]; `--feature Name=False` enabling the feature ([TS-3](arc42.md#ts-3)) [src/bflat/BuildCommand.cs:L562]; the unvalidated `--libc` ([TS-4](arc42.md#ts-4)) [src/bflat/BuildCommand.cs:L352], [src/bflat/BuildCommand.cs:L386], [src/bflat/BuildCommand.cs:L887]; the outer `BuildLayouts` semaphore that is never created ([TS-5](arc42.md#ts-5)) [src/bflat/bflat.csproj:L185-188], [src/bflat/bflat.csproj:L189-249]; and documented versus actual behaviour for `DEBUG` and `library.so` ([TS-6](arc42.md#ts-6)) [README.md:L113], [src/bflat/ILBuildCommand.cs:L142-157], [samples/DynamicLibrary/README.md:L11], [src/bflat/BuildCommand.cs:L274-298]. The risks to weigh first are the unbuilt artifact mirror ([R-9](arc42.md#r-9)), the unmeasured memory per compile and Job duration ([R-17](arc42.md#r-17), [R-18](arc42.md#r-18)), the unconfirmed derived requirements ([R-20](arc42.md#r-20)), the contract behaviour the verbatim contract does not define ([R-34](arc42.md#r-34)) and the caller input and artifact read paths versus gateway-only ingress ([R-35](arc42.md#r-35)).

### 11.1 Retrospective

The checks recorded in the [acceptance report](acceptance-report.md) confirmed mechanically, at `5c2a614`, that every cited path exists and every cited line range lies inside its file, that every "no match" search, re-run, still finds nothing, and that every search stating a result reproduces it; an earlier reading checked a sample of 88 line citations against their ranges and found that all support their claims, a sample that is not acceptance evidence ([R-42](arc42.md#r-42)). Not verified are the remaining citations, which were not read against their claims, and uncited as-is claims, which were not sought exhaustively ([R-42](arc42.md#r-42)); any build or test, because no project build, package restore, application run or test-suite run was made, although some implementation checks separately invoked the C# compiler on individual source files outside the repository; any Azure or Kubernetes behaviour, which was not exercised; the size figures, which were not re-measured ([R-24](arc42.md#r-24)); memory per compile and Job duration, which are unmeasured ([R-17](arc42.md#r-17), [R-18](arc42.md#r-18)); and the placement of the target-first preface in the assembled technical specification, which lies outside this run ([R-43](arc42.md#r-43)).

Full detail: [arc42.md chapter 11](arc42.md#11-risks-and-technical-debt).

## 12. Glossary

The terms below are the core terms, worded as in arc42.md. For any other term, see the extended glossary in [arc42.md chapter 12](arc42.md#12-glossary) and the arc42.md chapter that the passage condenses.

| Term | Definition |
| --- | --- |
| bflat | The C# compiler that merges Roslyn and NativeAOT into one ahead-of-time cross-compiler [README.md:L19-21]; also the name of its executable [src/bflat/bflat.csproj:L195-196] |
| Layout | The directory tree under the layout root, `BFLAT_HOME` or else `AppContext.BaseDirectory` [src/bflat/CommonOptions.cs:L89], from which bflat reads reference assemblies in `ref/` unless the standard library is None [src/bflat/CommonOptions.cs:L99-120], target libraries in `lib/` unless `BFLAT_LIB` replaces that path [src/bflat/BuildCommand.cs:L352-406], and the default `lld` and `llvm-objcopy` in `bin/`, with `.exe` on Windows hosts, unless `BFLAT_LD` or `BFLAT_OBJCOPY` names another path [src/bflat/BuildCommand.cs:L806-812], [src/bflat/BuildCommand.cs:L1051-1056]. `BuildLayouts` builds one per supported host under `layouts/` [src/Directory.Build.props:L3], [src/bflat/bflat.csproj:L192-197], holding the extracted host content [src/bflat/bflat.csproj:L201-207], [src/bflat/bflat.csproj:L123-183], the ZeroLib builds [src/bflat/bflat.csproj:L227-249] and the self-compiled binary, `bflat.exe` on Windows hosts [src/bflat/bflat.csproj:L195-196], [src/bflat/bflat.csproj:L216] |
| NativeAOT | The .NET ahead-of-time compiler based on CoreCLR, which bflat merges with Roslyn [README.md:L19-21] |
| Z1 | Trust zone of the upstream services, named "GitHub-hosted services" in the technical specification's zone model (§6.4.1.2, see [§8.1](arc42.md#81-security)): the GitHub Packages feed of `bflattened`, from which BFlat.Compiler is restored [BUILDING.md:L5-22], [.github/workflows/cicd.yml:L30-33], [src/bflat/bflat.csproj:L34]; the Releases of `bflattened/runtime` and `bflattened/blobs`, which serve the release ZIPs [src/bflat/bflat.csproj:L12-17], [src/bflat/bflat.csproj:L101-121]; nuget.org; and Actions artifact storage and the Releases API, which receive the workflow's artifact uploads and its guarded draft release and asset uploads [.github/workflows/cicd.yml:L75-114], [.github/workflows/cicd.yml:L120-219]. Assumption: nuget.org is a restore source, placed in this zone by the specification's grouping rather than by GitHub hosting (reason: no package source configuration is checked in [`git ls-tree -r --name-only 5c2a614`: no NuGet.config]). Observed for the release ZIPs only: HTTPS release bases and version tags fixed in the project file, and no checksum step [src/bflat/bflat.csproj:L12-17], [src/bflat/bflat.csproj:L101-121]; package versions are fixed by the package references instead [src/bflat/bflat.csproj:L33-37]. Assumption: the release ZIPs are trusted through TLS and their pinned version tags (reason: the specification's zone model) |
| Z2 | Trust zone of the build host, a contributor machine or the `ubuntu-latest` runner [BUILDING.md:L7-24], [.github/workflows/cicd.yml:L18]. It holds the NuGet source configuration with a clear-text credential [BUILDING.md:L15-22], [.github/workflows/cicd.yml:L30-33]; the release-ZIP cache at `DownloadCachePath`, a default rather than a fixed path [src/bflat/bflat.csproj:L42], whose ZIPs are used in place of downloads [src/bflat/bflat.csproj:L101-121]; and `layouts/` [src/Directory.Build.props:L3], [src/bflat/bflat.csproj:L192-207]. Assumption: the cache default is the project's `obj/` directory (reason: the repository does not set `BaseIntermediateOutputPath` [`git grep -n "<BaseIntermediateOutputPath" 5c2a614 -- src`: no match], so the .NET SDK default applies). Assumption: whoever controls the host controls every layout it builds (reason: the technical specification's zone model, see [§8.1](arc42.md#81-security)) |
| Z3 | Trust zone of the compiler workstation: the bflat process; its layout (`ref/`, `lib/`, `bin/`) under `BFLAT_HOME`, else `AppContext.BaseDirectory` [src/bflat/CommonOptions.cs:L89-120], [src/bflat/BuildCommand.cs:L352-406]; the `BFLAT_*` variables, which replace the library, linker and `llvm-objcopy` paths [src/bflat/BuildCommand.cs:L352-406], [src/bflat/BuildCommand.cs:L806-812], [src/bflat/BuildCommand.cs:L1051-1056] and enable timings [src/bflat/PerfWatch.cs:L25]; the sources, by default every `.cs` file under the current directory, and the outputs [src/bflat/CommonOptions.cs:L76-97]. bflat starts the linker and `llvm-objcopy` as child processes [src/bflat/BuildCommand.cs:L1024-1034]. Assumption: layout, environment and command line are fully trusted, and bflat has the invoking user's privileges (reason: the technical specification's zone model, see [§8.1](arc42.md#81-security)) |
| Z4 | Trust zone of target execution: the produced executable, shared library or `.efi` image, the OS loader, libraries in the executable's directory and UEFI firmware (see [§8.1](arc42.md#81-security)). No zone-wide protection is observed: the hardening and run-path arguments are Linux-only linker arguments, `-z now -z relro -z noexecstack` [src/bflat/BuildCommand.cs:L911] and `-rpath "$ORIGIN"` [src/bflat/BuildCommand.cs:L958] for Linux outputs and `-pie` for Linux executables unless `--no-pie` is given [src/bflat/BuildCommand.cs:L970-976], while Windows and UEFI images take the separate `-flavor link` branch [src/bflat/BuildCommand.cs:L818-898]; `-c`, `BFLAT_LD` and `--ldflags` can bypass or change these arguments (see [§8.1](arc42.md#81-security)). Assumption: on Linux the loader resolves `$ORIGIN` to the binary's own directory, so libraries beside it are found (reason: loader behaviour lies outside the repository and is not verified by this run) |
| ZeroLib | The minimal standard library selected with `--stdlib:zero` [README.md:L54]; it has no garbage collector [src/zerolib/README.md:L1-8] and no exception handling [samples/Snake/README.md:L5], and its throw helpers call `Environment.FailFast` instead [src/zerolib/Internal/Stubs.cs:L49-54] |

Full detail: [arc42.md chapter 12](arc42.md#12-glossary).

## References

See [arc42.md References](arc42.md#references); the numbering is the same.

- [1] bflat repository at commit `5c2a614db4c525ab973b7fdb6c417fff850963e9`, github.com/bflattened/bflat.
- [2] arc42 template, github.com/arc42/arc42-template.
- [3] ISO/IEC 25010, Systems and software Quality Requirements and Evaluation (SQuaRE): product quality model.
- [4] NIST SP 800-53 Rev. 5, Security and Privacy Controls for Information Systems and Organizations, publication record csrc.nist.gov/pubs/sp/800/53/r5/upd1/final, which links the full text on nvlpubs.nist.gov.
- [5] NERC Critical Infrastructure Protection (CIP) reliability standards, nerc.com.
- [6] Kubernetes documentation, "Jobs" and "Volume types" (for `emptyDir`), kubernetes.io.
- [7] @mermaid-js/mermaid-cli 11.17.1, the renderer of the diagrams in `img/`.
- [8] Microsoft C# language reference: documentation comments, records and numeric promotions, learn.microsoft.com.
- [9] The documentation request: derived requirements, technology stack assumptions and the proposed submission API contract.
- [10] UEFI Specification, for the EFI structure and member names attributed in ZeroLib comments (external, not verified in this run), uefi.org.
- [11] Win32 `LocalAlloc` documentation, for the meaning of flag `0x40` (external), learn.microsoft.com.
