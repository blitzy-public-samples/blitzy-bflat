# arc42 Architecture Documentation: bflat and its projected future state, the bflat build service on AKS

This document is a condensed companion of [arc42.md](arc42.md) in the same arc42 format; it presents the projected future state, the bflat build service on AKS (Proposal), first, and then the as-is bflat system that the proposal wraps.

**Document basis.** Every as-is statement describes the repository at revision `5c2a614db4c525ab973b7fdb6c417fff850963e9` [1], and every statement condenses one of [arc42.md](arc42.md), which holds the full tables, citations and decision records. Labels apply per claim: an observed claim carries a plain-text citation at the deciding statement, for example [src/bflat/PerfWatch.cs:L25], or, for an absence claim, the revision-scoped `git grep` or `git ls-tree` command that finds no match; a Proposal claim says "Proposal", or sits under a heading, caption or diagram marked "(Proposal)"; an assumption is written as `Assumption: <premise> (reason: <reason>)`; and request content is attributed as `(request: <section>)`. The exact texts "Not found in the code; confirm with NYPA", "to be verified with NYPA", "to be defined" and "derived, to be confirmed with NYPA" keep the meanings arc42.md gives them. Nothing was built or run for either document.

## 1. Introduction and Goals

![Target architecture at a glance (Proposal)](img/context-view-target.png)

*Basis: Proposal; Z1 upstream services existing (request: target architecture).*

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
| No network endpoint: only `build`, `build-il` and `--info` | [src/bflat/Program.cs:L46-54] | Submission service behind API Management |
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

1. **Security.** Proposal: an unauthenticated or unauthorised request, or a tampered upstream zip, is rejected before any compile runs ([ADR-014](arc42.md#adr-014) to [ADR-016](arc42.md#adr-016), [ADR-018](arc42.md#adr-018)).
2. **Reliability.** A bflat exit code is passed through [src/bflat/BuildCommand.cs:L1036-1037], [src/bflat/BuildCommand.cs:L1068]; Proposal: a hung `lld` or `llvm-objcopy` does not hold capacity indefinitely, and every Job reaches a terminal state under `activeDeadlineSeconds` ("to be defined") with no Job retry ([ADR-011](arc42.md#adr-011)); Jobs that end without a bflat exit carry no `exitCode` ([R-34](arc42.md#r-34)).
3. **Maintainability.** Proposal: a new bflat release is adopted by replacing the layout image, with no service code change ([ADR-012](arc42.md#adr-012)); version selection per request is "to be defined" ([R-38](arc42.md#r-38)).
4. **Portability.** Each layout carries the target libraries and the UEFI ZeroLib builds [src/bflat/bflat.csproj:L64-83], [src/bflat/bflat.csproj:L227-247]; Proposal: a request for any of the six library targets, or for UEFI x64 or arm64, is compiled on a Linux node pool ([ADR-010](arc42.md#adr-010)).
5. **Performance efficiency.** Proposal: concurrent compiles do not exhaust nodes, with per-Job requests and limits "to be defined" until memory is measured ([R-17](arc42.md#r-17)) and the cluster autoscaler ([ADR-021](arc42.md#adr-021)).

### 1.3 Stakeholders

The stakeholders are the roles the request names (request: documentation request): the NYPA Senior Architect, the NYPA cloud infrastructure team, NYPA QA, NYPA penetration testers, developers and build scripts invoking bflat, the bflat upstream maintainer, who is the sole release actor [.github/workflows/cicd.yml:L121], and the system integrator delivery team; their expectations and primary chapters are in [arc42.md §1.3](arc42.md#13-stakeholders).

Full detail: [arc42.md chapter 1](arc42.md#1-introduction-and-goals).

## 2. Architecture Constraints

All three projects target `net10.0` [src/bflat/bflat.csproj:L6], [src/debloat/debloat.csproj:L5], [src/bflat.Tests/bflat.Tests.csproj:L4], and the compiler depends on three prerelease packages: BFlat.Compiler 10.0.0-rc.1.25527.1 [src/bflat/bflat.csproj:L13], [src/bflat/bflat.csproj:L34], Microsoft.CodeAnalysis.CSharp 5.0.0-2.final [src/bflat/bflat.csproj:L19], [src/bflat/bflat.csproj:L35] and System.CommandLine 2.0.0-beta4.22272.1 [src/bflat/bflat.csproj:L36]. BFlat.Compiler is restored from GitHub Packages, which requires an authenticated GitHub account and a personal access token even to read packages [BUILDING.md:L5-24]. The compiler runs only on Windows or Linux hosts on x64 or arm64 [src/bflat/BuildCommand.cs:L170-182], and the source is licensed under AGPL-3.0 [LICENSE]. NYPA's engagement process, in which a BRD goes in, ARC documents come out, and the build is followed by NYPA QA and a penetration test, is a constraint as stated by NYPA (request: documentation request); it is not found in the repository [`git grep -n -i -w -E "nypa|brd" 5c2a614`: no match]. Full detail: [arc42.md chapter 2](arc42.md#2-architecture-constraints).

## 3. Context and Scope

**Basis:** Observed in code; Assumption (nuget.org as a package source); Proposal (the closing pointer of §3.2 only).

This chapter describes the as-is context; the target context is the chapter 1 diagram, which is Proposal.

### 3.1 Business Context

**Basis:** Observed in code.

Developers and build scripts invoke the `bflat` CLI through its `build`, `build-il` and `--info` entry points [src/bflat/Program.cs:L46-54]. The CLI produces native executables, and native shared libraries that other languages call through FFI [README.md:L32], for x64 and arm64 glibc Linux, arm64 bionic Linux, x64 and arm64 Windows, and x64 and arm64 UEFI, the last only with `--stdlib:zero` [README.md:L23-28]. Users obtain the compiler from the Releases tab and unzip it onto `PATH`, or install it with `winget` on Windows [README.md:L36-40]; releases are created only in CD mode and only by the upstream maintainer, who is the sole release actor [.github/workflows/cicd.yml:L120-135].

### 3.2 Technical Context

**Basis:** Observed in code; Assumption (nuget.org as a package source); Proposal (closing pointer only).

![As-is technical context: command-line arguments, response files, BFLAT_ environment variables and C# sources enter the bflat process, which reads the layout, spawns lld and llvm-objcopy and writes binaries that run against Win32, libSystem.Native, UEFI firmware or C-ABI callers; package restore and BuildLayouts reach GitHub Packages, GitHub Releases and nuget.org at build time](img/context-view-technical-as-is.png)

*Basis: Observed in code; nuget.org is an assumption. Inputs [src/bflat/Program.cs:L46-85], [src/bflat/CommonOptions.cs:L89-97]; layout [src/bflat/CommonOptions.cs:L99-120], [src/bflat/BuildCommand.cs:L352-406]; child processes [src/bflat/BuildCommand.cs:L1024-1066]; build-time upstream [src/bflat/bflat.csproj:L33-37], [src/bflat/bflat.csproj:L101-121].*

At run time, bflat reads its arguments [src/bflat/Program.cs:L46-85], `@file` response files [src/bflat/bflat.csproj:L220-225], five optional environment variables that relocate or extend the toolchain or enable timings [src/bflat/CommonOptions.cs:L89], [src/bflat/BuildCommand.cs:L355], [src/bflat/BuildCommand.cs:L806], [src/bflat/BuildCommand.cs:L1051], [src/bflat/PerfWatch.cs:L25], the C# sources [src/bflat/CommonOptions.cs:L91-97] and the layout under its home path [src/bflat/CommonOptions.cs:L99-120], [src/bflat/BuildCommand.cs:L352-406], and it runs `lld` and `llvm-objcopy` as synchronous child processes [src/bflat/BuildCommand.cs:L1024-1066]. At build time, package restore reaches GitHub Packages [src/bflat/bflat.csproj:L34], [BUILDING.md:L5-22], [.github/workflows/cicd.yml:L30-33], and `BuildLayouts` downloads 21 pinned ZIPs from GitHub Releases, skipped while the versioned ZIP is cached [src/bflat/bflat.csproj:L14], [src/bflat/bflat.csproj:L17], [src/bflat/bflat.csproj:L85-121], [src/bflat/bflat.csproj:L201-207]. Assumption: build-time NuGet restore of the remaining packages comes from nuget.org (reason: the repository configures only the GitHub Packages source; the remaining packages come from the SDK's default source).

The bflat compiler itself opens no network connection [`git grep -n -w -E "HttpClient|WebClient|Socket|TcpClient|WebRequest" 5c2a614 -- "src/bflat/*.cs"`: no match]; it uses local files and child processes [src/bflat/BuildCommand.cs:L1024-1034]. The system has no server or network endpoint [src/bflat/Program.cs:L46-54], and no database, managed data volume or message bus [`git ls-tree -r --name-only 5c2a614`: no service, schema or broker configuration], [`git grep -n -w -E "HttpListener|Kestrel|SqlConnection|DbContext" 5c2a614 -- src`: no match]. HTTP API: none. Not found in the code; confirm with NYPA. Database: none. Not found in the code; confirm with NYPA. Data volume: none. Not found in the code; confirm with NYPA.

Proposal: the target context, with callers, Entra ID, API Management, the cluster and the existing upstream services, is the diagram that opens [chapter 1](#1-introduction-and-goals).

Full detail: [arc42.md chapter 3](arc42.md#3-context-and-scope).

## 4. Solution Strategy

This chapter's basis runs in three steps: the first paragraph is observed in code, the second is Proposal, and the third pairs observed smells with responses labelled Proposal or accepted. bflat fuses the C# front end and the native back end in one process, handing the IL assembly from a `MemoryStream` to the type system without an intermediate file [src/bflat/BuildCommand.cs:L254-257], [src/bflat/BflatTypeSystemContext.cs:L29-46]. It bundles its cross-toolchain in each layout, extracted from pinned archives, 21 distinct ZIPs across the four hosts [src/bflat/bflat.csproj:L85-96], [src/bflat/bflat.csproj:L201-207]. The layout is the integration contract [src/bflat/CommonOptions.cs:L89], [src/bflat/CommonOptions.cs:L99-120], and the CLI is stateless: with no file list it compiles every `.cs` file under the current directory [src/bflat/CommonOptions.cs:L91-97], and every run is a full build [src/bflat/BuildCommand.cs:L146-1069].

Proposal: the target wraps bflat rather than rewriting it; runs one Kubernetes Job per compile; ships each layout as an immutable container image, one per host and bflat version; puts internal Azure API Management in front as the only entry for API calls; keeps sources, binaries and diagnostics in private Blob Storage scoped to the caller; gives callers Entra ID identities and workloads managed identities with Key Vault instead of stored credentials; feeds the unchanged build from an approved mirror with recorded digests; and describes infrastructure as code and a CD flow in design only.

Of the known smells, the god method `Handle` ([TS-30](arc42.md#ts-30)) is accepted, and the ignored return values of the second and third `llvm-objcopy` passes ([TS-1](arc42.md#ts-1)) are accepted here, with the code fix outside this run, while unbounded blocking calls on child processes ([TS-2](arc42.md#ts-2)) are bounded in the Proposal by the Job deadline. Full detail, with every smell and its response: [arc42.md chapter 4](arc42.md#4-solution-strategy).

## 5. Building Block View

**Basis:** Observed in code (§5.1 to §5.3, as-is blocks); Proposal (§5.1 target diagram and block names, §5.2 target paragraph, §5.4, §5.5).

### 5.1 Whitebox Overall System

**Basis:** Observed in code (as-is diagram and block list); Proposal (target diagram and block names).

![As-is level 1 building blocks: the CI/CD workflow runs the layout builder, debloat and the test harness; the layout builder compiles the bflat compiler and ZeroLib into the layouts folder, which every other block consumes; no ProjectReference connects the projects](img/building-block-view-level1-as-is.png)

*Basis: Observed in code. No ProjectReference between projects [src/bflat.Tests/bflat.Tests.csproj:L1-20]; `LayoutsDirectory` [src/Directory.Build.props:L3]; workflow steps [.github/workflows/cicd.yml:L34-118]; layout builder [src/bflat/bflat.csproj:L185-250].*

![Target level 1 building blocks (Proposal): Entra ID, API Management, submission service, compile Job, layout image, build agents, artifact mirror, Blob Storage, Key Vault, Azure Monitor and the network controls, with the existing Z1 upstream services reached only through the firewall](img/building-block-view-level1-target.png)

*Basis: Proposal; Z1 upstream services existing (request: target architecture). The blocks are those of [§5.4](#54-target-building-blocks-proposal).*

The twelve as-is building blocks, each with its location and deciding citation:

- **CLI host** (`src/bflat/Program.cs`, `src/bflat/CommandBase.cs`): root command and verbs [src/bflat/Program.cs:L46-85] and the verb adapter [src/bflat/CommandBase.cs:L21-26].
- **Option catalogue** (`src/bflat/CommonOptions.cs`): shared options [src/bflat/CommonOptions.cs:L26-74] and input, reference and resource discovery [src/bflat/CommonOptions.cs:L91-141].
- **C# front end** (`src/bflat/ILBuildCommand.cs`): `CSharpCompilation` with predefined symbols and output kind [src/bflat/ILBuildCommand.cs:L131-247].
- **Native compilation engine** (`src/bflat/BuildCommand.cs`): type system, policies, optional scanner, RyuJIT object file and exports file [src/bflat/BuildCommand.cs:L333-797].
- **Type-system bridge** (`src/bflat/BflatTypeSystemContext.cs`): in-memory PE and PDB registered as the compiled module [src/bflat/BflatTypeSystemContext.cs:L29-46].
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

Inside the compiler process, the CLI host hands the chosen verb to a `CommandBase` handler [src/bflat/CommandBase.cs:L21-26], the C# front end builds the `CSharpCompilation` [src/bflat/ILBuildCommand.cs:L131-247], the type-system bridge registers the in-memory PE as the compiled module [src/bflat/BflatTypeSystemContext.cs:L29-46], the native compilation engine writes the object file [src/bflat/BuildCommand.cs:L764-768], and the link and symbol stage runs `lld` and, when requested, `llvm-objcopy` [src/bflat/BuildCommand.cs:L1036-1066], while `PerfWatch` times each phase [src/bflat/PerfWatch.cs:L20-50].

Proposal: the submission service has endpoints, validation, manifest creation, Job creation and reads through a namespace-scoped Role, status records and artifact listing; a compile Job pod holds the stage init container, bflat as the main container's entry process with its `lld` and `llvm-objcopy` children, the `emptyDir` work root and the publish step ([R-33](arc42.md#r-33)).

### 5.3 Interfaces

**Basis:** Observed in code.

The interfaces that cross module boundaries are the CLI [src/bflat/Program.cs:L46-85], [src/bflat/BuildCommand.cs:L93-132], [src/bflat/ILBuildCommand.cs:L40-60], five optional environment variables [src/bflat/CommonOptions.cs:L89], [src/bflat/BuildCommand.cs:L355], [src/bflat/BuildCommand.cs:L806], [src/bflat/BuildCommand.cs:L1051], [src/bflat/PerfWatch.cs:L25] ([§8.5](#85-configuration)), the layout contract [src/bflat/CommonOptions.cs:L99-120], [src/bflat/BuildCommand.cs:L352-406], the `lld` invocation, whose exit code becomes bflat's [src/bflat/BuildCommand.cs:L1037], [src/bflat/BuildCommand.cs:L1068], the three-pass `llvm-objcopy` invocation [src/bflat/BuildCommand.cs:L1044-1064], `jitinterface_<arch>` [src/bflat/InstructionSetHelpers.cs:L78-96], the exports files [src/bflat/BuildCommand.cs:L770-782] and the C ABI of produced binaries [src/bflat/BuildCommand.cs:L839-848]. There is no network API and no OpenAPI document [`git ls-tree -r --name-only 5c2a614`: no OpenAPI document].

### 5.4 Target Building Blocks (Proposal)

**Basis:** Proposal; Assumption (role names).

- **API Management:** Proposal: internal virtual network mode; JWT validation, role checks, the per-caller rate limit ("to be defined"), routing to the submission service and gateway-generated error bodies.
- **Submission service:** Proposal: .NET 10 ASP.NET Core minimal API; request validation, manifest creation, Job creation and reads, status records and artifact listing.
- **Compile Job:** Proposal: one Job per accepted request running the unchanged bflat, with a stage init container, a publish step, a Job-wide deadline ("to be defined") and no retry.
- **Layout image:** Proposal: one image per host and bflat version, holding the layout, setting `BFLAT_HOME` and invoking bflat through its real binary path.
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

`bflat build` resolves options and inputs [src/bflat/CommonOptions.cs:L91-141], has Roslyn emit the IL assembly into a `MemoryStream` and returns 1 on compile errors [src/bflat/BuildCommand.cs:L250-271], hands the module to the type system through an anonymous memory-mapped file [src/bflat/BflatTypeSystemContext.cs:L29-46], runs the IL scanner only when optimizing [src/bflat/BuildCommand.cs:L622-667], and writes the object file [src/bflat/BuildCommand.cs:L749-768] and, only for shared libraries, the exports file [src/bflat/BuildCommand.cs:L770-782]. With `-c` it returns 0 and keeps the intermediates [src/bflat/BuildCommand.cs:L794-797]; otherwise it runs `lld` [src/bflat/BuildCommand.cs:L1036-1038], deletes the intermediates best-effort [src/bflat/BuildCommand.cs:L1040-1042] and, only after `lld` returns 0, for Linux targets with `--separate-symbols`, runs three `llvm-objcopy` passes [src/bflat/BuildCommand.cs:L1044-1066] before it returns the exit code [src/bflat/BuildCommand.cs:L1068].

### 6.2 Layout Bootstrap

**Basis:** Observed in code.

A developer or CI step runs `dotnet build src/bflat/bflat.csproj -t:BuildLayouts` [BUILDING.md:L43]; `BuildLayouts` depends on the SDK `Build` [src/bflat/bflat.csproj:L188] and then, per host [src/bflat/bflat.csproj:L185-207], skips the downloads while the versioned ZIP exists [src/bflat/bflat.csproj:L103], extracts behind semaphores [src/bflat/bflat.csproj:L123-183], compiles bflat with itself through `runbflat.rsp` [src/bflat/bflat.csproj:L209-225] and builds ZeroLib with eight `build-il` runs [src/bflat/bflat.csproj:L227-249]. In CI only, `debloat`, the symbol split and the archives follow [.github/workflows/cicd.yml:L40-74], and the outer `BuildLayouts` semaphore is never created ([TS-5](arc42.md#ts-5)).

### 6.3 Link Failure with Exit-Code Passthrough

**Basis:** Observed in code.

bflat starts `lld` and waits with no timeout [src/bflat/BuildCommand.cs:L1024-1037]; when `lld` returns a non-zero code, bflat attempts to delete the object file and the exports file, ignoring any failure [src/bflat/BuildCommand.cs:L1040-1042], skips `llvm-objcopy`, whose condition requires an exit code of 0 [src/bflat/BuildCommand.cs:L1044-1046], and returns `lld`'s code unchanged to the invoker [src/bflat/BuildCommand.cs:L1068].

### 6.4 Compile Job Lifecycle on AKS (Proposal)

**Basis:** Proposal (Kubernetes Job semantics cited to [6]).

![Target sequence of the compile Job lifecycle (Proposal): gateway rejections 401, 403 and 429; service rejections 400, 403, 413 and 503; admission with a manifest and 202 Queued; staging, bflat and publication branches ending TimedOut, Failed or Succeeded; the terminal record written before the Job is deleted; caller-scoped status and artifact reads](img/sequence-job-lifecycle-target.png)

*Basis: Proposal (request: Proposed submission API contract); state precedence and rules as in [arc42.md §6.4](arc42.md#64-compile-job-lifecycle-on-aks-proposal); Kubernetes Job semantics [6].*

Proposal: the service creates one Kubernetes Job per accepted request, with `backoffLimit` 0 and restart policy `Never`, so a failure is not retried, and `activeDeadlineSeconds` ("to be defined") bounds the whole Job from Job start [6]; Kubernetes can occasionally start a Job's program twice even so [6] ([R-32](arc42.md#r-32)). Proposal: the Job, not the caller, enables timings and sets `BFLAT_HOME` in the bflat container's environment; an init container stages exactly the manifest's blob versions into `src/`, bflat writes into `out/`, and a publish step, whose mechanism is not selected ([R-33](arc42.md#r-33)), copies the publishable files to Blob Storage.

Proposal: the contract states are `Queued`, `Running`, `Succeeded`, `Failed` and `TimedOut`, and the service derives them with the first matching case winning: `TimedOut` when the Job has the `DeadlineExceeded` condition; `Failed` when bflat exited non-zero, when bflat exited 0 and publication failed, or when the pod failed before bflat started or the bflat container was terminated without a process exit; `Succeeded` when bflat exited 0 and publication completed; `Running` when bflat has started and no case above applies; and `Queued` while the Job exists and bflat has not started. Proposal: `exitCode` is reported only when the bflat container ended by process exit and is omitted where bflat did not exit, and `startedAt` is omitted when bflat never started ([R-34](arc42.md#r-34)); the service writes the terminal status record before it deletes the Job ([R-37](arc42.md#r-37)).

### 6.5 CD Release Flow (Proposal)

**Basis:** Proposal; Observed in code (the as-is hand-off points).

Proposal: a mirror job on a build agent reads the GitHub credential from Key Vault through workload identity, fetches the dependency closure and the 21 release ZIPs [src/bflat/bflat.csproj:L85-96], [src/bflat/bflat.csproj:L201-207] through the Azure Firewall FQDN allowlist into a quarantine path, and the first promotion of a version is authorised by a NYPA approver who reviews the quarantined content and records its SHA-256 digests under change control ([R-28](arc42.md#r-28)); how the credential reaches NuGet without a persisted clear-text file is not selected ([R-39](arc42.md#r-39)). Proposal: every later mirror run recomputes the digests and blocks promotion on a mismatch, and the agent copies the approved ZIPs into the versioned `DownloadCachePath` file names, so that the unchanged `BuildLayouts`, whose download targets run only when those files are absent [src/bflat/bflat.csproj:L101-121], makes no upstream download before `debloat` and the push of layout images to ACR.

Full detail: [arc42.md chapter 6](arc42.md#6-runtime-view).

## 7. Deployment View

**Basis:** Observed in code (§7.1, the bflat CLI of §7.3); Proposal (§7.2, §7.3, §7.4).

### 7.1 As-Is Deployment

**Basis:** Observed in code.

On a workstation, bflat is installed by unzipping a release archive and adding its root to `PATH`, or on Windows through `winget` [README.md:L36-40]; the archive root holds the binary and the layout it reads [src/bflat/CommonOptions.cs:L89]. The build runs as one job on a GitHub-hosted `ubuntu-latest` runner [.github/workflows/cicd.yml:L13-20] that builds, debloats, archives and uploads the layouts, runs the tests in CI mode and, in CD mode, tags and creates a draft release with its assets [.github/workflows/cicd.yml:L22-219].

### 7.2 Target Deployment on AKS (Proposal)

**Basis:** Proposal; Z1 upstream services existing.

![Target deployment (Proposal): inside the NYPA Azure virtual network, internal API Management fronts an AKS cluster with a system node pool, Linux x64 and arm64 node pools and the submission, compile-jobs and build-agents namespaces; ACR, Blob Storage and Key Vault sit behind private endpoints, Azure Firewall carries the build agents' egress to the existing Z1 upstream, and Azure Monitor collects container output; a generic delivery-platform block stands apart from the bflat workload](img/deployment-view-target.png)

*Basis: Proposal; Z1 upstream services existing. The delivery-platform block is generic and separate from the bflat workload.*

Proposal: the bflat workload runs in one NYPA Azure virtual network, with internal API Management as the only entry for API calls and an AKS cluster with a system node pool, Linux x64 and Linux arm64 node pools, and the namespaces `submission`, `compile-jobs` and `build-agents`. Proposal: ACR Premium, Blob Storage and Key Vault are reached only through private endpoints with private DNS zones, Azure Firewall carries the build agents' egress to the existing Z1 upstream services through an FQDN allowlist, the node log agent sends container output to Azure Monitor and Log Analytics, and Entra ID issues the caller tokens. Proposal: ZeroLib and the UEFI target are output targets of the compile Jobs, not part of the hosting ([§8.6](#86-zerolib-fail-fast-model)).

The deployment view shows one further element, the generic block "Delivery platform (separate from the bflat workload)". [Omitted: not delivered, because it would cross the platform boundary.]

### 7.3 Placement and Exposure

**Basis:** Observed in code (bflat CLI); Proposal (every other element).

The bflat CLI runs on a workstation or a CI runner and has no listener [src/bflat/Program.cs:L46-54]. Proposal: approved callers reach only the internal API Management over HTTPS, the only inbound path for API calls, which forwards the validated caller identity to the submission service only; the submission service accepts inbound traffic only from API Management's subnet; compile Job pods and build agents have no inbound path; compile Job pod egress goes only to cluster DNS, the Entra ID token endpoint and the Blob private endpoint, and build-agent egress goes through Azure Firewall to the allowlisted upstream hosts ([R-40](arc42.md#r-40)); and callers read their own output path through the Blob private endpoint only if NYPA accepts it ([R-35](arc42.md#r-35)). Proposal: none of these paths claims that reachability, name resolution or any Azure Government capability has been verified.

### 7.4 Azure Government Placement (Proposal)

**Basis:** Proposal.

Proposal: AKS, ACR Premium, Blob Storage, Key Vault, API Management, Entra ID, Azure Monitor and Log Analytics, Azure Firewall and private endpoints (Private Link) each have a proposed role, and every placement and availability entry reads "to be verified with NYPA".

Azure Government services: Not found in the code; confirm with NYPA.

Full detail: [arc42.md chapter 7](arc42.md#7-deployment-view).

## 8. Cross-cutting Concepts

**Basis:** Observed in code (as-is concepts); Proposal (target concepts); Assumption (external behaviour cited to References).

### 8.1 Security

**Basis:** Observed in code (zones Z1 to Z4, credentials as-is); Proposal (target zones, credentials target, control mapping).

![Target security zones (Proposal): callers enter only through Entra ID and API Management; the submission service, the compile Job pods (Z3) and the build agents (Z2) run in separate namespaces; image pulls and log collection are node-level paths; Z1 upstream is reachable only from the build agents through the firewall allowlist; Z4 stays outside the cluster; the caller Blob read path is conditional](img/security-zones-target.png)

*Basis: Proposal; Z1 existing; Z4 unchanged. Paths and identities as in [arc42.md §7.3](arc42.md#73-placement-and-exposure).*

- **Z1 GitHub-hosted services.** Trusted through TLS and pinned version tags; content is not checksum-verified [src/bflat/bflat.csproj:L13-17], [src/bflat/bflat.csproj:L101-121]. Proposal: reachable only from the build agents through the FQDN allowlist.
- **Z2 Build host.** Whoever controls the host controls every layout it builds [BUILDING.md:L7-24], [.github/workflows/cicd.yml:L18], [.github/workflows/cicd.yml:L33]. Proposal: becomes the `build-agents` namespace with workload identity.
- **Z3 Compiler workstation.** Layout, environment and command line are fully trusted; bflat has the invoking user's privileges [src/bflat/CommonOptions.cs:L89], [src/bflat/BuildCommand.cs:L352-395], [src/bflat/BuildCommand.cs:L806-812]. Proposal: becomes the compile Job pods, with no inbound path, pod egress only to cluster DNS, the Entra ID token endpoint and the Blob private endpoint, `BFLAT_HOME` fixed in the image and no caller-set environment.
- **Z4 Target execution.** Protected by the binary's hardening flags; the executable's directory is on the library search path [src/bflat/BuildCommand.cs:L911], [src/bflat/BuildCommand.cs:L957-958], [src/bflat/BuildCommand.cs:L975-976]. Proposal: unchanged and outside the cluster.

As-is, the contributor setup stores a GitHub personal access token under the `ClearTextPassword` key of an untracked `nuget.config` [BUILDING.md:L15-24], and the workflow registers `secrets.GITHUB_TOKEN` with `--store-password-in-clear-text` [.github/workflows/cicd.yml:L33]. Proposal: callers use Entra ID tokens, workloads use workload identity, and the one remaining GitHub credential is held in Key Vault ([R-39](arc42.md#r-39)); credentials are named here, never valued.

Proposal: the control mapping relates NIST SP 800-53 AC-3, AC-4, AU-2, AU-12, CM-2, CM-3, CM-7, IA-2, IA-5, SC-7, SC-8, SC-28, SI-7, SR-3 and SR-4 [4] and NERC CIP-005, CIP-007, CIP-010, CIP-011 and CIP-013 [5] to concrete design elements; every mapping says "supports" and nothing stronger, and every as-is entry reads "Not found in the code; confirm with NYPA". Applicability of each control to this system is to be confirmed with NYPA. This mapping does not claim compliance with NERC CIP, NIST SP 800-53 or FedRAMP.

### 8.2 Error Handling and Exit Codes

**Basis:** Observed in code (process exit codes); Proposal (Job terminal reasons and contract states).

bflat returns 0 on success or with `-c`; 1 for Roslyn errors, for a missing library directory, or for an exception caught around `parser.Invoke` in release builds; the `lld` code, passed through; the first `llvm-objcopy` pass's code; the launcher's child code after a symlinked launch; and the codes the System.CommandLine parser defines [src/bflat/BuildCommand.cs:L259-271], [src/bflat/BuildCommand.cs:L390-394], [src/bflat/BuildCommand.cs:L794-797], [src/bflat/BuildCommand.cs:L1036-1068], [src/bflat/Program.cs:L32-42], [src/bflat/Program.cs:L81-100]. Proposal: Kubernetes conditions such as `DeadlineExceeded` and pod failure reasons such as `OOMKilled` [6] are Job terminal reasons, not bflat exit codes, and are never reported as one; the contract states follow the state precedence of [§6.4](#64-compile-job-lifecycle-on-aks-proposal).

### 8.3 Observability

**Basis:** Observed in code (as-is); Proposal (target).

Each `PerfWatch` phase, from `Total` [src/bflat/Program.cs:L44] to `Objcopy` [src/bflat/BuildCommand.cs:L1058], prints `<name>: <elapsed>` on stdout when timing is enabled [src/bflat/PerfWatch.cs:L41-47], while compiler diagnostics go to stderr [src/bflat/BuildCommand.cs:L265-268]. Proposal: the Job enables timings, container logs reach Azure Monitor and Log Analytics through the cluster's node agent, the phase lines are parsed into duration metrics, and health is reported on three separate signals, namely the bflat exit code from the main container, the Job terminal reason and log-based alerts, with alert thresholds "to be defined".

### 8.4 Determinism

**Basis:** Observed in code; Proposal (fixed Job work path).

`--deterministic` adds `/Brepro` to PE and EFI links [src/bflat/BuildCommand.cs:L824-825], the `build` path always uses a deterministic Roslyn compilation [src/bflat/ILBuildCommand.cs:L162], and `debloat` relies on this, because it merges assemblies only when their bytes match after normalisation [src/debloat/Program.cs:L54-64]; absolute source paths embedded in the debug information by default limit reproducibility across directories ([TS-20](arc42.md#ts-20)) [src/bflat/ILBuildCommand.cs:L206-209], [src/bflat/BuildCommand.cs:L250-252]. Proposal: every Job uses the same fixed work-directory path.

### 8.5 Configuration

**Basis:** Observed in code; Proposal (target environment rule).

Settings are named with their kind and declaring or reading location, never with a value: the environment variables `BFLAT_HOME` [src/bflat/CommonOptions.cs:L89], `BFLAT_LIB` [src/bflat/BuildCommand.cs:L355-395], `BFLAT_LD` [src/bflat/BuildCommand.cs:L806-812], `BFLAT_OBJCOPY` [src/bflat/BuildCommand.cs:L1051-1056] and `BFLAT_TIMINGS` [src/bflat/PerfWatch.cs:L25]; the MSBuild properties and items declared in `src/bflat/bflat.csproj` [src/bflat/bflat.csproj:L4-10], [src/bflat/bflat.csproj:L12-20], [src/bflat/bflat.csproj:L39-43], [src/bflat/bflat.csproj:L45-96]; `LayoutsDirectory` [src/Directory.Build.props:L3]; and the workflow keys [.github/workflows/cicd.yml:L8-20], [.github/workflows/cicd.yml:L33]. Proposal: `BFLAT_HOME` is fixed in the image, and callers cannot set environment variables, because the contract has no such field ([§5.5](#55-proposed-submission-api-contract-proposal)).

### 8.6 ZeroLib Fail-Fast Model

**Basis:** Observed in code.

ZeroLib and the UEFI target define the freestanding programs bflat produces; they are not bflat's hosting model, which is the bflat process and its layout [src/bflat/CommonOptions.cs:L89], [src/zerolib/README.md:L1-8]. ZeroLib has no exceptions, so every error path calls `Environment.FailFast` [src/zerolib/Internal/Stubs.cs:L51-159], and nothing is ever freed: "We don't have a GC. This is all memory leaks." [src/zerolib/README.md:L6].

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

- **QS-01, QS-02.** The harness compiles a hello program and runs the binary, each within 30,000 ms [src/bflat.Tests/BflatCompilation.cs:L48-52], [src/bflat.Tests/BflatCompilationResult.cs:L18-22].
- **QS-03 to QS-05.** Default builds are 1–2 MB [README.md:L62]; the four size flags give under 1 MB, with a 708 kB example on Windows and about 300 kB with UPX [README.md:L107]; a `--stdlib:zero` build of the Snake sample is 10–50 kB [samples/Snake/README.md:L19].
- **QS-06.** When `lld` fails, bflat returns an exit code identical to `lld`'s and attempts to delete the intermediates [src/bflat/BuildCommand.cs:L1036-1042], [src/bflat/BuildCommand.cs:L1068].
- **QS-07 to QS-10 (Proposal).** A tool that hangs inside a Job ends `TimedOut` with no `exitCode` (`activeDeadlineSeconds` "to be defined"); a caller over its rate limit gets 429 with `Retry-After` (rate limit "to be defined"); admitted work beyond cluster capacity waits as `Queued` (maximum concurrent Jobs and queue wait "to be defined"); a Job the cluster cannot create gives 503 ("to be defined").
- **QS-11 to QS-14 (Proposal).** Memory per compile and Job duration are "to be defined"; an upstream ZIP or package that mismatches its recorded checksum stops promotion and raises an alert ("to be defined"); a request without a valid token or role, or for another caller's Job, gets 401, 403 or 404 (latency "to be defined"); sources larger than the limit get 413 (size limit "to be defined").

Full detail: [arc42.md chapter 10](arc42.md#10-quality-requirements).

## 11. Risks and Technical Debt

arc42.md records 32 debt rows, [TS-1](arc42.md#ts-1) to [TS-32](arc42.md#ts-32), from the six named defects, the technical specification's gap inventory and this documentation run's own observations, and 40 risk rows, [R-1](arc42.md#r-1) to [R-40](arc42.md#r-40), covering every unbuilt Proposal element, the unmeasured quantities and the open items. The six named defects come first: the discarded exit codes of `llvm-objcopy` passes 2 and 3 ([TS-1](arc42.md#ts-1)) [src/bflat/BuildCommand.cs:L1059-1064]; no child-process timeouts ([TS-2](arc42.md#ts-2)) [src/bflat/BuildCommand.cs:L1031-1032], [src/bflat/Program.cs:L38-39]; `--feature Name=False` enabling the feature ([TS-3](arc42.md#ts-3)) [src/bflat/BuildCommand.cs:L562]; the unvalidated `--libc` ([TS-4](arc42.md#ts-4)) [src/bflat/BuildCommand.cs:L352], [src/bflat/BuildCommand.cs:L386], [src/bflat/BuildCommand.cs:L887]; the outer `BuildLayouts` semaphore that is never created ([TS-5](arc42.md#ts-5)) [src/bflat/bflat.csproj:L185-188], [src/bflat/bflat.csproj:L189-249]; and documented versus actual behaviour for `DEBUG` and `library.so` ([TS-6](arc42.md#ts-6)) [README.md:L113], [src/bflat/ILBuildCommand.cs:L142-157], [samples/DynamicLibrary/README.md:L11], [src/bflat/BuildCommand.cs:L274-298]. The risks to weigh first are the unbuilt artifact mirror ([R-9](arc42.md#r-9)), the unmeasured memory per compile and Job duration ([R-17](arc42.md#r-17), [R-18](arc42.md#r-18)), the unconfirmed derived requirements ([R-20](arc42.md#r-20)), the contract behaviour the verbatim contract does not define ([R-34](arc42.md#r-34)) and the artifact read path versus gateway-only ingress ([R-35](arc42.md#r-35)).

### 11.1 Retrospective

Every citation in arc42.md, and every citation copied here from it, was read against the repository at HEAD `5c2a614`; not verified are any build or test, which were not run, the size figures, which were not re-measured ([R-24](arc42.md#r-24)), memory per compile and Job duration, which are unmeasured ([R-17](arc42.md#r-17), [R-18](arc42.md#r-18)), and the placement of the target-first preface in the assembled technical specification, which lies outside this run.

Full detail: [arc42.md chapter 11](arc42.md#11-risks-and-technical-debt).

## 12. Glossary

The terms below are the core terms, worded as in arc42.md, which also defines every other term this document uses.

| Term | Definition |
| --- | --- |
| bflat | The C# compiler that merges Roslyn and NativeAOT into one ahead-of-time cross-compiler [README.md:L19-21]; also the name of its executable [src/bflat/bflat.csproj:L195-196] |
| Layout | The directory tree a bflat binary reads under its home path: `ref/`, `lib/` and `bin/` [src/bflat/CommonOptions.cs:L89-120], [src/bflat/BuildCommand.cs:L352-406], built per host under `layouts/` [src/bflat/bflat.csproj:L192-197] |
| NativeAOT | The .NET ahead-of-time compiler based on CoreCLR, which bflat merges with Roslyn [README.md:L19-21] |
| Z1 | Trust zone of the GitHub-hosted services: GitHub Packages, the Releases of `bflattened/runtime` and `bflattened/blobs`, nuget.org (assumption) and Actions storage, trusted through TLS and pinned version tags [src/bflat/bflat.csproj:L13-17] |
| Z2 | Trust zone of the build host, a contributor machine or the `ubuntu-latest` runner, whose controller controls every layout it builds [BUILDING.md:L7-24], [.github/workflows/cicd.yml:L18] |
| Z3 | Trust zone of the compiler workstation, where the layout, environment and command line are fully trusted [src/bflat/CommonOptions.cs:L89], [src/bflat/BuildCommand.cs:L352-395] |
| Z4 | Trust zone of target execution, where produced binaries run under their hardening flags [src/bflat/BuildCommand.cs:L911], [src/bflat/BuildCommand.cs:L975-976] |
| ZeroLib | The minimal standard library selected with `--stdlib:zero`, with no GC and no exceptions [src/zerolib/README.md:L1-8], [README.md:L54] |

Full detail: [arc42.md chapter 12](arc42.md#12-glossary).

## References

See [arc42.md References](arc42.md#references); the numbering is the same.

- [1] bflat repository at commit `5c2a614db4c525ab973b7fdb6c417fff850963e9`, github.com/bflattened/bflat.
- [2] arc42 template, github.com/arc42/arc42-template.
- [3] ISO/IEC 25010, Systems and software Quality Requirements and Evaluation (SQuaRE): product quality model.
- [4] NIST SP 800-53 Rev. 5, Security and Privacy Controls for Information Systems and Organizations, nvlpubs.nist.gov.
- [5] NERC Critical Infrastructure Protection (CIP) reliability standards, nerc.com.
- [6] Kubernetes documentation, "Jobs" and "Volume types" (for `emptyDir`), kubernetes.io.
- [7] @mermaid-js/mermaid-cli 11.17.1, the renderer of the diagrams in `img/`.
- [8] Microsoft C# language reference: documentation comments, records and numeric promotions, learn.microsoft.com.
- [9] The documentation request: derived requirements, technology stack assumptions and the proposed submission API contract.
- [10] UEFI Specification, for the EFI structure and member names attributed in ZeroLib comments (external, not verified in this run), uefi.org.
- [11] Win32 `LocalAlloc` documentation, for the meaning of flag `0x40` (external), learn.microsoft.com.
