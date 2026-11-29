# arc42 Architecture Documentation: bflat and the proposed bflat build service on AKS

This document presents the proposed bflat build service on AKS (Proposal) first, in chapter 1, and then documents the as-is bflat system that the proposal wraps.

**Document basis.** Every as-is statement describes the repository at revision `5c2a614db4c525ab973b7fdb6c417fff850963e9`, committed on 2025-10-27 [1]. The document serves two readerships: NYPA's Senior Architect, who judges whether observed fact, proposal and assumption are kept apart, and NYPA's cloud infrastructure team, who assess the Azure and Kubernetes design. Labels apply per claim, where a claim is a sentence, a list item, a table cell or a diagram caption. An observed claim carries a plain-text citation at the deciding statement: a path and line range for a line claim, for example [src/bflat/PerfWatch.cs:L25], a bare path for a whole-file claim, for example [LICENSE], and, for an absence claim, the revision-scoped `git grep` or `git ls-tree` command that finds no match. A Proposal claim says "Proposal", or sits under a heading, table caption, diagram title or subgraph label marked "(Proposal)"; in a section whose basis line lists more than one label, each Proposal claim says "Proposal" itself. An assumption is written as `Assumption: <premise> (reason: <reason>)`. Request content is attributed as `(request: <section>)`, and external facts cite the numbered [References](#references). Four exact texts carry fixed meanings: "Not found in the code; confirm with NYPA" marks a target-state feature with no counterpart in the repository, "to be verified with NYPA" marks Azure Government availability, "to be defined" marks a value, version or limit that nobody has set, and "derived, to be confirmed with NYPA" marks every derived requirement NYPA-BR-01 to NYPA-BR-12. Nothing was built or run for this document: no build, restore or test command was executed, every as-is statement rests on reading the files at the revision above, and size figures taken from earlier measurements are labelled assumptions ([R-24](#r-24)).

## 1. Introduction and Goals

bflat is a C# compiler that merges Roslyn and NativeAOT into one ahead-of-time cross-compiler [README.md:L19-21]. It produces native executables, or native shared libraries that other languages call through FFI [README.md:L32], for glibc and bionic Linux, Windows and UEFI [README.md:L23-28]. Today it runs as a command-line process on a workstation or a CI runner and exposes no network endpoint [src/bflat/Program.cs:L46-54]. This chapter opens with the proposed target, then states the derived requirements (§1.1), the quality goals (§1.2) and the stakeholders (§1.3).

**Architecture at a glance (Proposal).**

![Target architecture at a glance (Proposal): approved NYPA callers authenticate with Microsoft Entra ID and call internal API Management, which forwards to the submission service on AKS; one compile Job pod per request stages sources, runs the unchanged bflat and publishes outputs to private Blob Storage; build agents mirror the existing Z1 upstream services through Azure Firewall](img/context-view-target.png)

*Basis: Proposal; Z1 upstream services existing (request: target architecture).*

- **Submission.** Proposal: approved NYPA callers obtain Microsoft Entra ID tokens and call the internal Azure API Management over HTTPS. API Management validates the token and the role, applies a per-caller rate limit ("to be defined") and passes the validated caller identity to a thin .NET 10 submission service that only API Management can reach ([§6.4](#64-compile-job-lifecycle-on-aks-proposal), [§7.3](#73-placement-and-exposure)).
- **One compile per Pod attempt.** Proposal: the service creates one Kubernetes Job per accepted request, and its Pod runs one intended bflat invocation; `backoffLimit` 0 and restart policy `Never` express that a failure is not retried. That is not an exactly-once guarantee, because Kubernetes can occasionally start a Job's program twice [6] ([R-32](#r-32)). `lld`, and `llvm-objcopy` only for Linux targets with `--separate-symbols` after `lld` succeeds, run as bflat's child processes [src/bflat/BuildCommand.cs:L1036-1066]. Proposal: `activeDeadlineSeconds` ("to be defined") bounds the Job's whole duration from Job start, including scheduling, image pull, staging, bflat and publication [6]; it is not a timer on the compiler process.
- **Job steps.** Proposal: an init container stages the source versions named in the submission manifest into `src/` of an `emptyDir`; bflat runs as the main container's entry process and writes into `out/`; a publish step copies the publishable files to Blob Storage, and its mechanism is not selected ([R-33](#r-33)). Proposal: bflat itself makes no network or Blob call, the kubelet pulls the layout image from ACR, the Job sets `BFLAT_TIMINGS`, callers cannot set environment variables, and container output reaches Azure Monitor through the node's log agent.
- **Status.** Proposal: the service creates and reads Jobs through the Kubernetes API with a namespace-scoped Role, writes the manifest and status records to Blob Storage, and deletes a Job only after its terminal status record is written ([§6.4](#64-compile-job-lifecycle-on-aks-proposal)).
- **Bootstrap.** Proposal: build agents fetch the existing upstream packages (package restore) and release ZIPs (release-asset download) through the firewall allowlist. Approved content, with digests under change control, is held in Blob Storage and handed to the unchanged `BuildLayouts` ([§6.5](#65-cd-release-flow-proposal)). The mirror job reads its GitHub credential from Key Vault through workload identity, and layout images are pushed to ACR.

The as-is findings below are observed in code and justify the proposal; the right-hand column is Proposal.

| As-is finding | Evidence | Target response (Proposal) |
| --- | --- | --- |
| `build` writes process-wide `SettingsTunnel` statics for non-DotNet libraries | [src/bflat/BuildCommand.cs:L321-329] | One intended bflat invocation per Pod attempt; duplicate starts are [R-32](#r-32) |
| `lld`, `llvm-objcopy` and the launcher re-exec are awaited with no timeout | [src/bflat/BuildCommand.cs:L1031-1032], [src/bflat/Program.cs:L38-39] | Job-wide `activeDeadlineSeconds` ("to be defined") |
| Intermediates are placed beside the output | [src/bflat/BuildCommand.cs:L764], [src/bflat/BuildCommand.cs:L773] | Service-owned `-o` inside the Job's `out/` |
| The layout root is `BFLAT_HOME`, else `AppContext.BaseDirectory` | [src/bflat/CommonOptions.cs:L89] | The image sets `BFLAT_HOME` |
| A symlinked launch re-executes the target as a child | [src/bflat/Program.cs:L32-42] | The image invokes the real binary path |
| Each layout holds all six library targets, and the UEFI ZeroLib builds | [src/bflat/bflat.csproj:L64-83], [src/bflat/bflat.csproj:L227-247] | Linux node pools only; Windows and UEFI outputs are cross-compiled and not executed ([R-29](#r-29)) |
| No network endpoint: only `build`, `build-il` and `--info` | [src/bflat/Program.cs:L46-54] | Submission service behind API Management |
| Release ZIPs download when absent from the cache; no checksum step | [src/bflat/bflat.csproj:L101-121] | Approved mirror with recorded digests |
| GitHub Packages restore needs a GitHub credential, stored in clear text | [BUILDING.md:L5-22], [.github/workflows/cicd.yml:L30-33] | Credential held in Key Vault; its non-persisted supply to NuGet is open ([R-39](#r-39)) |
| One `ubuntu-latest` runner builds, tests and releases | [.github/workflows/cicd.yml:L15-20] | AKS-hosted build agents and a CD flow, design only |
| Timing lines appear only when `BFLAT_TIMINGS` holds the value the code checks | [src/bflat/PerfWatch.cs:L25], [src/bflat/PerfWatch.cs:L41-49] | The Job enables timings; three separate health signals ([§8.3](#83-observability)) |

Assumption: the arc42 template referenced by the request was not available to this run; the structure follows the standard arc42 template, with the chapter titles and table column sets the request fixes (reason: no attachment was provided; see [R-21](#r-21) and [2]).

Assumption: NYPA-BR-01 to NYPA-BR-12 are derived from NYPA's stated future state, not taken from the NYPA BRD (reason: the BRD text is unavailable; see [R-20](#r-20)).

### 1.1 Requirements Overview

Assumption: NYPA-BR-01 to NYPA-BR-12 are derived from NYPA's stated future state, not taken from the NYPA BRD text; every row is derived, to be confirmed with NYPA (reason: the NYPA BRD text is not available (request: Derived requirements)). The requirement wording, target elements and as-is texts are quoted from the request (request: Derived requirements); the trace to design elements is in [traceability.md](traceability.md).

| Requirement | Implementation |
| --- | --- |
| **NYPA-BR-01** bflat MUST run as containerised Linux workloads on AKS instead of as an unzipped archive on workstations and one runner. | Applies as proposed: the unchanged bflat runs as one Kubernetes Job per compile on Linux x64 and arm64 node pools; today it is a CLI on workstations and one runner<br>Proposal: Job per compile on x64 and arm64 Linux node pools; images in ACR.<br>As-is (request text): Single-process CLI, no container (cicd.yml, Program.cs).<br>Observed in code: a single-process CLI whose root command registers only `build`, `build-il` and `--info` [src/bflat/Program.cs:L46-54], distributed as an unzipped archive on `PATH` [README.md:L36-40] and built on one `ubuntu-latest` runner [.github/workflows/cicd.yml:L15-20]; this confirms the request text.<br>Design: [§1.1](#11-requirements-overview), [§4](#4-solution-strategy), [§5.1](#51-whitebox-overall-system), [§6.4](#64-compile-job-lifecycle-on-aks-proposal), [§7.2](#72-target-deployment-on-aks-proposal), [§10](#10-quality-requirements) (QS-07, QS-09, QS-11); [ADR-010](#adr-010), [ADR-011](#adr-011), [ADR-012](#adr-012), [ADR-021](#adr-021).<br>Label: derived, to be confirmed with NYPA. |
| **NYPA-BR-02** New components MUST be .NET and Azure services; bflat itself is not rewritten. | Applies as proposed: the only new code component is the .NET 10 submission service, plus Azure services; bflat is not rewritten<br>Proposal: .NET 10 submission service; Azure services listed in the stack table below.<br>As-is (request text): bflat is .NET 10 (net10.0); no hosted component exists.<br>Observed in code: `net10.0` in all three projects [src/bflat/bflat.csproj:L6], [src/debloat/debloat.csproj:L5], [src/bflat.Tests/bflat.Tests.csproj:L4]; no hosted component, because the only entry points are the CLI verbs [src/bflat/Program.cs:L46-54]; this confirms the request text.<br>Design: [§2](#2-architecture-constraints), [§4](#4-solution-strategy), [§5.4](#54-target-building-blocks-proposal); [ADR-013](#adr-013).<br>Label: derived, to be confirmed with NYPA. |
| **NYPA-BR-03** Compile capability MUST be reachable through an API gateway or equivalent with authentication, authorisation and rate limiting. | Applies as proposed: API Management fronts the submission service with JWT validation, roles and rate limiting; the code has no network endpoint<br>Proposal: Azure API Management in front of the submission service, with the proposed contract.<br>As-is (request text): No network endpoint; no counterpart.<br>Observed in code: no network endpoint; the root command offers only `build`, `build-il` and `--info` [src/bflat/Program.cs:L46-54].<br>Design: [§4](#4-solution-strategy), [§5.4](#54-target-building-blocks-proposal), [§5.5](#55-proposed-submission-api-contract-proposal), [§6.4](#64-compile-job-lifecycle-on-aks-proposal), [§7.3](#73-placement-and-exposure), [§8.1](#81-security), [§10](#10-quality-requirements) (QS-08, QS-13); [ADR-013](#adr-013), [ADR-014](#adr-014), [ADR-015](#adr-015).<br>Not found in the code; confirm with NYPA<br>Label: derived, to be confirmed with NYPA. |
| **NYPA-BR-04** Connections to the outside world MUST be controlled: inbound only through the gateway, outbound only to an allowlist. | Applies as proposed: ingress only through internal API Management, unless NYPA accepts the conditional caller read path (R-35), and egress only through the allowlist, whose host list is open (R-40); today the compiler opens no connection, and outbound connections happen at package restore and in the BuildLayouts downloads<br>Proposal: Private endpoints, network policies, egress firewall with an allowlist of upstream hosts (zones Z1 to Z4).<br>As-is (request text): The CLI and BuildLayouts open outbound HTTPS to GitHub and NuGet with no control (bflat.csproj L101–121).<br>Observed in code, correcting the request text: the bflat compiler opens no network connection [`git grep -n -w -E "HttpClient\|WebClient\|Socket\|TcpClient\|WebRequest" 5c2a614 -- "src/bflat/*.cs"`: no match]. Outbound connections happen at package restore, from the GitHub Packages source configured in [BUILDING.md:L5-22] and [.github/workflows/cicd.yml:L30-33], and in the `BuildLayouts` downloads [src/bflat/bflat.csproj:L101-121]. The compiler itself uses local files and child processes [src/bflat/BuildCommand.cs:L1024-1034].<br>Design: [§4](#4-solution-strategy), [§7.2](#72-target-deployment-on-aks-proposal), [§7.3](#73-placement-and-exposure), [§8.1](#81-security); [ADR-018](#adr-018), [ADR-019](#adr-019).<br>Label: derived, to be confirmed with NYPA. |
| **NYPA-BR-05** Identity and secrets MUST NOT use clear-text credentials. | Applies as proposed: Entra ID for callers, and workload identity with Key Vault for workloads; the GitHub credential the mirror job still needs is stored in Key Vault, and its supply to NuGet without a persisted clear-text file is open (R-39)<br>Proposal: Microsoft Entra ID for callers; workload identity and Key Vault for the workloads.<br>As-is (request text): Clear-text PAT in nuget.config and GITHUB_TOKEN registration (BUILDING.md L7–24; cicd.yml L33).<br>Observed in code: the documented contributor `nuget.config` holds the credential under the `ClearTextPassword` key [BUILDING.md:L15-20], and the workflow registers its token with `--store-password-in-clear-text` [.github/workflows/cicd.yml:L33]; this confirms the request text.<br>Design: [§4](#4-solution-strategy), [§6.5](#65-cd-release-flow-proposal), [§8.1](#81-security), [§8.5](#85-configuration); [ADR-015](#adr-015), [ADR-016](#adr-016).<br>Label: derived, to be confirmed with NYPA. |
| **NYPA-BR-06** The solution MUST support a split between Azure Government and commercial Azure regions. | Applies as proposed: a per-service placement table in which every Azure Government entry reads "to be verified with NYPA"<br>Proposal: A per-service placement table; every availability entry reads "to be verified with NYPA".<br>As-is (request text): No cloud dependency; no counterpart.<br>Observed in code: no cloud dependency [`git grep -n -i -w -E "azure\|kubernetes\|aks" 5c2a614`: no match].<br>Design: [§7.4](#74-azure-government-placement-proposal); [ADR-024](#adr-024).<br>Not found in the code; confirm with NYPA<br>Label: derived, to be confirmed with NYPA. |
| **NYPA-BR-07** [Omitted: not delivered, because it would cross the platform boundary.], separate from the bflat workload. | Applies as proposed, in part: the deployment view shows a generic delivery-platform block separate from the bflat workload; the rest is not delivered, because it would cross the platform boundary (R-31)<br>Proposal: A delivery-platform block in the deployment view, outside the bflat namespaces.<br>As-is (request text): Not part of the repository; no counterpart.<br>Observed in code: no counterpart [`git ls-tree -r --name-only 5c2a614`: no container, cluster or infrastructure-as-code file].<br>Design: [§7.2](#72-target-deployment-on-aks-proposal), [§11](#11-risks-and-technical-debt) ([R-31](#r-31)); no ADR.<br>Not found in the code; confirm with NYPA<br>Label: derived, to be confirmed with NYPA. |
| **NYPA-BR-08** Compile health and duration MUST be observable. | Applies as proposed: the Job enables timings, container logs reach Azure Monitor, and exit codes, Job reasons and alerts are reported separately; today bflat prints timings and returns exit codes, but nothing collects them<br>Proposal: Container logs to Azure Monitor and Log Analytics; BFLAT_TIMINGS phase lines parsed into metrics; Job exit code as the health signal; alert rules at design level.<br>As-is (request text): BFLAT_TIMINGS phase output and the process exit code exist; nothing collects them.<br>Observed in code: phase lines appear only when `BFLAT_TIMINGS` holds the value checked at [src/bflat/PerfWatch.cs:L25] and are printed by [src/bflat/PerfWatch.cs:L41-49]; the exit code is returned [src/bflat/BuildCommand.cs:L1068]; nothing collects them [`git grep -n BFLAT_TIMINGS 5c2a614 -- .github`: no match]; this confirms the request text.<br>Design: [§6.4](#64-compile-job-lifecycle-on-aks-proposal), [§8.3](#83-observability); [ADR-020](#adr-020).<br>Label: derived, to be confirmed with NYPA. |
| **NYPA-BR-09** Toolchain inputs MUST be verifiable and reproducible. | Applies as proposed: an approved mirror with recorded digests, whose first promotion a NYPA approver authorises (R-28), feeds the unchanged build; today versions are pinned and no checksum is verified<br>Proposal: Mirror of the 21 pinned upstream zips in ACR or Blob Storage, with checksum verification at mirror time.<br>As-is (request text): Pinned version tags, no checksum verification.<br>Observed in code: pinned versions and download bases [src/bflat/bflat.csproj:L12-20]; an existence-only download condition [src/bflat/bflat.csproj:L101-121]; no checksum [`git grep -n -i -E "sha256\|sha512\|checksum" 5c2a614`: no match]. The ZIPs come from GitHub Releases [src/bflat/bflat.csproj:L14], [src/bflat/bflat.csproj:L17], while GitHub Packages serves the BFlat.Compiler NuGet restore [src/bflat/bflat.csproj:L34], [BUILDING.md:L5-22].<br>Design: [§4](#4-solution-strategy), [§6.2](#62-layout-bootstrap), [§6.5](#65-cd-release-flow-proposal), [§8.1](#81-security), [§10](#10-quality-requirements) (QS-12); [ADR-018](#adr-018).<br>Label: derived, to be confirmed with NYPA. |
| **NYPA-BR-10** Sources, binaries and diagnostics MUST be held in private storage with access scoped to the submitting caller. | Applies as proposed: private Blob Storage with caller-scoped paths, separate identities and owner checks, with scope granularity and the identity split open (R-36) and retention "to be defined"; today only the local file system is used<br>Proposal: Blob Storage with private endpoints; per-caller container or path scope; retention "to be defined".<br>As-is (request text): Local file system only; no counterpart.<br>Observed in code: inputs default to every `*.cs` under the current directory and the output to the current directory [src/bflat/CommonOptions.cs:L76-97].<br>Design: [§4](#4-solution-strategy), [§6.4](#64-compile-job-lifecycle-on-aks-proposal), [§7.2](#72-target-deployment-on-aks-proposal), [§7.3](#73-placement-and-exposure), [§8.1](#81-security), [§10](#10-quality-requirements) (QS-13); [ADR-017](#adr-017).<br>Not found in the code; confirm with NYPA<br>Label: derived, to be confirmed with NYPA. |
| **NYPA-BR-11** The target MUST be reproducible from code and released through an automated pipeline. | Applies as proposed: Bicep and a CD flow on AKS runners, in design only; today one GitHub Actions workflow builds, tests and uploads<br>Proposal: Infrastructure as code and a CD flow, described in design only; none is written in this run.<br>As-is (request text): One GitHub Actions workflow (cicd.yml) builds layouts, tests and uploads artifacts.<br>Observed in code: one workflow builds the layouts, debloats them, archives them, tests and uploads [.github/workflows/cicd.yml:L1-219]; there is no infrastructure as code [`git ls-tree -r --name-only 5c2a614`: no Bicep, Terraform or manifest file]; this confirms the request text.<br>Design: [§4](#4-solution-strategy), [§6.5](#65-cd-release-flow-proposal), [§9](#9-architecture-decisions); [ADR-022](#adr-022), [ADR-023](#adr-023).<br>Label: derived, to be confirmed with NYPA. |
| **NYPA-BR-12** The design MUST be reviewable against NERC CIP and NIST 800-53 and ready for NYPA QA and a penetration test, without claiming compliance. | Applies as proposed: a control mapping labelled "supports" with concrete design elements, and a gap list in chapter 11; no compliance is claimed<br>Proposal: A control-to-design-element mapping labelled "supports", and a gap list in chapter 11.<br>As-is (request text): Not found in the code; confirm with NYPA.<br>Observed in code: no control mapping [`git grep -n -i -w -E "nist\|nerc\|fedramp" 5c2a614`: no match].<br>Design: [§8.1](#81-security), [§11](#11-risks-and-technical-debt); no ADR.<br>Label: derived, to be confirmed with NYPA. |

### 1.2 Quality Goals

The quality goals use the ISO/IEC 25010 characteristics [3]. Each scenario names the behaviour the target must show; the Implementation column labels each element as observed or Proposal.

| Priority | Quality goal (ISO 25010) | Scenario | Implementation |
| --- | --- | --- | --- |
| 1 | Security | An unauthenticated or unauthorised request, or a tampered upstream zip, is rejected before any compile runs | Proposal: API Management JWT validation, Entra ID roles, Key Vault with workload identity, checksum verification at mirror time ([ADR-014](#adr-014) to [ADR-016](#adr-016), [ADR-018](#adr-018)) |
| 2 | Reliability | A hung `lld` or `llvm-objcopy` does not hold capacity indefinitely, and every Job reaches a terminal state. A bflat exit code is reported only when bflat ran to its exit | Observed: exit-code passthrough [src/bflat/BuildCommand.cs:L1036-1037], [src/bflat/BuildCommand.cs:L1068]. Proposal: `activeDeadlineSeconds` ("to be defined"), no Job retry, and the state precedence of [§6.4](#64-compile-job-lifecycle-on-aks-proposal) ([ADR-011](#adr-011)); Jobs that end without a bflat exit carry no `exitCode` ([R-34](#r-34)) |
| 3 | Maintainability | A new bflat release is adopted by replacing the layout image, with no service code change | Proposal: one image per layout version ([ADR-012](#adr-012)); bflat not rewritten (NYPA-BR-02); version selection per request "to be defined" ([R-38](#r-38)) |
| 4 | Portability | A request for any of the six library targets, or for UEFI x64 or arm64, is accepted and compiled on a Linux node pool | Observed: each layout carries the target libraries and the UEFI ZeroLib builds [src/bflat/bflat.csproj:L64-83], [src/bflat/bflat.csproj:L227-247]. Proposal: x64 and arm64 pools ([ADR-010](#adr-010)). Not exercised by this run, which builds and runs nothing |
| 5 | Performance efficiency | Concurrent compiles do not exhaust nodes | Proposal: per-Job requests and limits "to be defined" until memory is measured ([R-17](#r-17)); cluster autoscaler ([ADR-021](#adr-021)) |

The secondary goals are analysability, through phase timings and logs ([§8.3](#83-observability)), and usability, through an unchanged CLI ([§5.3](#53-interfaces)).

### 1.3 Stakeholders

The roles are those the request names (request: documentation request); the expectations state what each role needs from this documentation.

| Role | Expectations | Primary chapters |
| --- | --- | --- |
| NYPA Senior Architect | Judges the quality and honesty of the documentation: observed fact, proposal and assumption kept apart, every as-is claim cited, and every unknown admitted | [§1](#1-introduction-and-goals), [§4](#4-solution-strategy), [§9](#9-architecture-decisions), [§11](#11-risks-and-technical-debt), [§11.1](#111-retrospective) |
| NYPA cloud infrastructure team | Assesses the Azure and Kubernetes design for completeness and coherence: building blocks, identities, network paths, Job lifecycle and placement | [§5.4](#54-target-building-blocks-proposal), [§5.5](#55-proposed-submission-api-contract-proposal), [§6.4](#64-compile-job-lifecycle-on-aks-proposal), [§6.5](#65-cd-release-flow-proposal), [§7.2](#72-target-deployment-on-aks-proposal) to [§7.4](#74-azure-government-placement-proposal), [§8.1](#81-security) |
| NYPA QA | Needs testable quality scenarios with measures, and an explicit list of what is unmeasured or "to be defined" | [§10](#10-quality-requirements), [§11](#11-risks-and-technical-debt) |
| NYPA penetration testers | Need the trust zones, the exposed paths and identities, the option allowlist exposure and the control mapping | [§7.3](#73-placement-and-exposure), [§8.1](#81-security), [§11](#11-risks-and-technical-debt) ([R-25](#r-25), [R-36](#r-36)) |
| Developers and build scripts invoking bflat | Rely on an unchanged CLI, exit-code contract, layout contract and configuration surface | [§5.3](#53-interfaces), [§6.1](#61-bflat-build), [§8.2](#82-error-handling-and-exit-codes), [§8.5](#85-configuration) |
| bflat upstream maintainer, the sole release actor [.github/workflows/cicd.yml:L121] | Owns the compiler, the runtime fork, the layout bootstrap and the releases that the target consumes unchanged | [§6.2](#62-layout-bootstrap), [§7.1](#71-as-is-deployment), [§9](#9-architecture-decisions) ([ADR-003](#adr-003), [ADR-006](#adr-006)) |
| System integrator delivery team | Builds the target from this design and needs every unbuilt element and open decision listed | [§5.4](#54-target-building-blocks-proposal) to [§7.4](#74-azure-government-placement-proposal), [§11](#11-risks-and-technical-debt) ([R-1](#r-1) to [R-40](#r-40)) |

## 2. Architecture Constraints

All three projects target `net10.0` [src/bflat/bflat.csproj:L6], [src/debloat/debloat.csproj:L5], [src/bflat.Tests/bflat.Tests.csproj:L4], and the compiler depends on three prerelease packages: BFlat.Compiler 10.0.0-rc.1.25527.1 [src/bflat/bflat.csproj:L13], [src/bflat/bflat.csproj:L34], Microsoft.CodeAnalysis.CSharp 5.0.0-2.final [src/bflat/bflat.csproj:L19], [src/bflat/bflat.csproj:L35] and System.CommandLine 2.0.0-beta4.22272.1 [src/bflat/bflat.csproj:L36]. BFlat.Compiler is restored from GitHub Packages, which requires an authenticated GitHub account and a personal access token even to read packages [BUILDING.md:L5-24]. The compiler runs only on Windows or Linux hosts on x64 or arm64: another host operating system throws, and another process architecture has no switch arm [src/bflat/BuildCommand.cs:L170-182]. The layout bootstrap has a fixed shape: `BuildLayouts` first depends on the SDK `Build` [src/bflat/bflat.csproj:L188], whose `BuildDependsOn` includes `CreateCompilerLayout` [src/bflat/bflat.csproj:L254-256], which extracts the SDK host's layout so that the SDK-built bflat can run, and only then does `BuildLayouts` loop over the four hosts [src/bflat/bflat.csproj:L185-207]. `CompilerHost` defaults automatically only on `win-x64` and `linux-x64` SDK hosts [src/bflat/bflat.csproj:L40-41]; on any other SDK host it must be supplied explicitly, which is a missing default, not a prohibition. The source is licensed under AGPL-3.0 [LICENSE]. NYPA's engagement process, in which a BRD goes in, ARC documents come out, and the build is followed by NYPA QA and a penetration test, is a constraint as stated by NYPA (request: documentation request); it is not found in the repository [`git grep -n -i -w -E "nypa|brd" 5c2a614`: no match].

## 3. Context and Scope

**Basis:** Observed in code; Assumption (nuget.org as a package source); Proposal (the closing pointer of §3.2 only).

This chapter describes the as-is context; the target context is the chapter 1 diagram, which is Proposal.

### 3.1 Business Context

**Basis:** Observed in code.

![As-is business context: developers and build scripts invoke the bflat CLI, which produces native executables, shared libraries and .efi images for Windows, Linux and UEFI firmware; foreign callers use the shared libraries; the maintainer publishes releases that users download from the Releases tab or winget](img/context-view-business-as-is.png)

*Basis: Observed in code. Targets and output kinds [README.md:L23-32]; distribution through the Releases tab, unzip and PATH, and winget [README.md:L36-40]; releases created in CD mode by the sole release actor [.github/workflows/cicd.yml:L120-219].*

Developers and build scripts invoke the `bflat` CLI through its `build`, `build-il` and `--info` entry points [src/bflat/Program.cs:L46-54]. The CLI produces native executables, and native shared libraries that other languages call through FFI [README.md:L32], for x64 and arm64 glibc Linux, arm64 bionic Linux, x64 and arm64 Windows, and x64 and arm64 UEFI, the last only with `--stdlib:zero` [README.md:L23-28]. A shared library exports the unmanaged entry points listed in its exports file [src/bflat/BuildCommand.cs:L770-782], which foreign callers bind to, as the repository's consumer sample shows [samples/DynamicLibrary/libraryconsumer.cs]. Users obtain the compiler from the Releases tab and unzip it onto `PATH`, or install it with `winget` on Windows [README.md:L36-40]; the binary releases are licensed under MIT [README.md:L42]. Releases are created only in CD mode and only by the upstream maintainer, who is the sole release actor [.github/workflows/cicd.yml:L120-135].

### 3.2 Technical Context

**Basis:** Observed in code; Assumption (nuget.org as a package source); Proposal (closing pointer only).

![As-is technical context: command-line arguments, response files, BFLAT_ environment variables and C# sources enter the bflat process, which reads the layout, spawns lld and llvm-objcopy and writes binaries that run against Win32, libSystem.Native, UEFI firmware or C-ABI callers; package restore and BuildLayouts reach GitHub Packages, GitHub Releases and nuget.org at build time](img/context-view-technical-as-is.png)

*Basis: Observed in code; nuget.org is an assumption. Inputs [src/bflat/Program.cs:L46-85], [src/bflat/CommonOptions.cs:L89-97]; layout [src/bflat/CommonOptions.cs:L99-120], [src/bflat/BuildCommand.cs:L352-406]; child processes [src/bflat/BuildCommand.cs:L1024-1066]; build-time upstream [src/bflat/bflat.csproj:L33-37], [src/bflat/bflat.csproj:L101-121].*

| Channel | Protocol or format | Evidence |
| --- | --- | --- |
| CLI arguments | Verb `build` or `build-il` with a file list and options, and root `--info` and `-v`, parsed by System.CommandLine | [src/bflat/Program.cs:L46-85], [src/bflat/BuildCommand.cs:L93-132], [src/bflat/ILBuildCommand.cs:L40-60] |
| Response files | An `@file` argument naming a file of arguments; the self-compile writes `runbflat.rsp` and passes it with `@` | [src/bflat/bflat.csproj:L220-225] |
| `BFLAT_HOME` | Environment variable naming the layout root; when unset, the root is `AppContext.BaseDirectory` | [src/bflat/CommonOptions.cs:L89] |
| `BFLAT_LIB` | Environment variable replacing the probed library path and its existence check | [src/bflat/BuildCommand.cs:L355-395] |
| `BFLAT_LD` | Environment variable naming the linker executable | [src/bflat/BuildCommand.cs:L806-812] |
| `BFLAT_OBJCOPY` | Environment variable naming the symbol tool executable | [src/bflat/BuildCommand.cs:L1051-1056] |
| `BFLAT_TIMINGS` | Environment variable that enables phase timing lines on stdout when it holds the value checked at the cited line | [src/bflat/PerfWatch.cs:L25], [src/bflat/PerfWatch.cs:L41-47] |
| C# sources | The files named on the command line, else every `*.cs` under the current directory, recursively | [src/bflat/CommonOptions.cs:L91-97] |
| Layout `ref/` | Reference assemblies under the home path; `zerolib.dll` only for `--stdlib:zero`, every other `*.dll` for DotNet | [src/bflat/CommonOptions.cs:L99-120] |
| Layout `lib/<os>/<arch>[/<libc>]` | Target libraries; the innermost directory must exist unless `BFLAT_LIB` is set | [src/bflat/BuildCommand.cs:L352-406] |
| Layout `bin/` | The `lld` and `llvm-objcopy` executables | [src/bflat/BuildCommand.cs:L806-812], [src/bflat/BuildCommand.cs:L1051-1056] |
| `lld` | One synchronous child process with a target-specific command line; its exit code is passed through | [src/bflat/BuildCommand.cs:L1024-1038] |
| `llvm-objcopy` | Three synchronous child processes, run after `lld` returns 0 for Linux targets with `--separate-symbols` | [src/bflat/BuildCommand.cs:L1044-1066] |
| `jitinterface_<arch>` | Native library loaded from the application directory for `-m native`, queried for the host CPU's instruction sets | [src/bflat/InstructionSetHelpers.cs:L88-96] |
| GitHub Packages | Build-time, authenticated NuGet restore of BFlat.Compiler from the `bflattened` feed, configured in the contributor `nuget.config` or registered by the workflow | [src/bflat/bflat.csproj:L34], [BUILDING.md:L5-22], [.github/workflows/cicd.yml:L30-33] |
| GitHub Releases | Build-time `DownloadFile` of 21 pinned ZIPs from the `bflattened/runtime` and `bflattened/blobs` release bases, skipped while the versioned ZIP is cached | [src/bflat/bflat.csproj:L14], [src/bflat/bflat.csproj:L17], [src/bflat/bflat.csproj:L85-121], [src/bflat/bflat.csproj:L201-207] |
| nuget.org | Assumption: build-time NuGet restore of the remaining packages comes from nuget.org (reason: the repository configures only the GitHub Packages source; the remaining packages come from the SDK's default source) | [src/bflat/bflat.csproj:L35-36], [src/bflat.Tests/bflat.Tests.csproj:L8-17] |
| GitHub Actions | One workflow on one `ubuntu-latest` runner, triggered by pull requests or by manual dispatch with a `version` input | [.github/workflows/cicd.yml:L1-20] |
| Produced binaries, Windows | PE executables or DLLs linked against Win32 import libraries such as `kernel32.lib` | [src/bflat/BuildCommand.cs:L881-897] |
| Produced binaries, Linux | ELF executables or shared objects with direct P/Invoke into `libSystem.Native` and the other listed native libraries, linked with glibc or bionic CRT objects | [src/bflat/BuildCommand.cs:L488-508], [src/bflat/BuildCommand.cs:L899-1018] |
| Produced binaries, UEFI | PE image with subsystem `EFI_APPLICATION` and entry point `EfiMain`, started by UEFI firmware | [src/bflat/BuildCommand.cs:L832-842] |
| C-ABI callers | Exported unmanaged entry points of a shared library, listed in its exports file | [src/bflat/BuildCommand.cs:L770-782], [samples/DynamicLibrary/libraryconsumer.cs] |

The system has no server or network endpoint: the root command offers only the two verbs and `--info` [src/bflat/Program.cs:L46-54]. HTTP API: none. Not found in the code; confirm with NYPA. It has no database, managed data volume or message bus [`git ls-tree -r --name-only 5c2a614`: no service, schema or broker configuration], [`git grep -n -w -E "HttpListener|Kestrel|SqlConnection|DbContext" 5c2a614 -- src`: no match], and no persistent service state. Database: none. Not found in the code; confirm with NYPA. Data volume: none. Not found in the code; confirm with NYPA. What exists instead is local: input sources in the current directory tree by default [src/bflat/CommonOptions.cs:L91-97]; the output in the current directory by default [src/bflat/CommonOptions.cs:L76-87] or at `-o`, with intermediates beside the output [src/bflat/BuildCommand.cs:L764], [src/bflat/BuildCommand.cs:L773]; the download cache and extraction semaphores of the bootstrap [src/bflat/bflat.csproj:L101-183]; the `layouts/` tree [src/Directory.Build.props:L3]; the test harness's temporary files [src/bflat.Tests/BflatCompilation.cs:L28-29]; and per-process state such as the `SettingsTunnel` writes [src/bflat/BuildCommand.cs:L321-329].

Proposal: the target context, with callers, Entra ID, API Management, the cluster and the existing upstream services, is the diagram that opens [chapter 1](#1-introduction-and-goals).

## 4. Solution Strategy

This chapter's basis runs in three steps: the first paragraph is observed in code, the second is Proposal, and the third pairs observed smells and anti-patterns with responses labelled Proposal or accepted. bflat fuses the C# front end and the native back end in one process: Roslyn emits the IL assembly into a `MemoryStream` [src/bflat/BuildCommand.cs:L254-257], which the type system reads through a memory-mapped view without an intermediate file [src/bflat/BflatTypeSystemContext.cs:L29-46]. It bundles its cross-toolchain: each layout carries `lld`, `llvm-objcopy`, the target libraries and the reference assemblies, extracted from pinned archives, 21 distinct ZIPs across the four hosts [src/bflat/bflat.csproj:L85-96], [src/bflat/bflat.csproj:L201-207]. The layout is the integration contract: the home path is `BFLAT_HOME` or the binary's directory [src/bflat/CommonOptions.cs:L89], and references and libraries are found under it by convention [src/bflat/CommonOptions.cs:L99-120]. The CLI is stateless: with no file list it compiles every `.cs` file under the current directory [src/bflat/CommonOptions.cs:L91-97], and every run is a full build [src/bflat/BuildCommand.cs:L146-1069]. The decision records behind this strategy are in [chapter 9](#9-architecture-decisions).

Proposal: the target wraps bflat rather than rewriting it ([§5.4](#54-target-building-blocks-proposal)); runs one Kubernetes Job per compile ([§6.4](#64-compile-job-lifecycle-on-aks-proposal)); ships each layout as an immutable container image, one per host and bflat version ([§5.4](#54-target-building-blocks-proposal)); puts internal Azure API Management in front as the only entry for API calls ([§7.3](#73-placement-and-exposure)); keeps sources, binaries and diagnostics in private Blob Storage scoped to the caller ([§6.4](#64-compile-job-lifecycle-on-aks-proposal)); gives callers Entra ID identities and workloads managed identities with Key Vault instead of stored credentials ([§8.1](#81-security)); feeds the unchanged build from an approved mirror with recorded digests ([§6.5](#65-cd-release-flow-proposal)); and describes infrastructure as code and a CD flow in design only ([§6.5](#65-cd-release-flow-proposal), [chapter 9](#9-architecture-decisions)).

The known smells and anti-patterns are observed in code, each with its evidence, and each is paired with its response. Process-wide mutable state: `Handle` writes `SettingsTunnel` statics for non-DotNet libraries [src/bflat/BuildCommand.cs:L321-329], which the Proposal contains by running one bflat process per Pod attempt, with duplicate starts left open as [R-32](#r-32). A god method: `Handle` spans every pipeline stage ([TS-30](#ts-30)), which is accepted. Ignored return values in the second and third `llvm-objcopy` passes ([TS-1](#ts-1)) are accepted here, with the code fix outside this run. Unbounded blocking calls on child processes ([TS-2](#ts-2)) are bounded in the Proposal by the Job deadline. Stringly-typed option parsing with silent drops ([TS-3](#ts-3), [TS-4](#ts-4), [TS-9](#ts-9)) is accepted in code, while the Proposal validates `--libc` and target combinations at the API and excludes `--feature` through the option shape rules. A trust-on-download supply chain ([TS-13](#ts-13), [TS-23](#ts-23)) is replaced in the Proposal by the approved mirror. Clear-text secrets ([TS-25](#ts-25)) move to Key Vault in the Proposal, while the GitHub authentication requirement remains ([R-39](#r-39)). A snowflake single runner with per-host copy-paste steps ([TS-12](#ts-12)), visible in the repeated per-host workflow lines [.github/workflows/cicd.yml:L40-114], is addressed in the Proposal by the CD design. The implicit file-system integration contract ([ADR-007](#adr-007)) is accepted and, in the Proposal, fixed in images. The prerelease dependencies ([chapter 2](#2-architecture-constraints)) are accepted.

## 5. Building Block View

**Basis:** Observed in code (§5.1 to §5.3, as-is blocks); Proposal (§5.1 and §5.2 target diagrams, §5.4, §5.5).

### 5.1 Whitebox Overall System

**Basis:** Observed in code (as-is diagram and table); Proposal (target diagram).

![As-is level 1 building blocks: the CI/CD workflow runs the layout builder, debloat and the test harness; the layout builder compiles the bflat compiler and ZeroLib into the layouts folder, which every other block consumes; no ProjectReference connects the projects](img/building-block-view-level1-as-is.png)

*Basis: Observed in code. No ProjectReference between projects [src/bflat.Tests/bflat.Tests.csproj:L1-20]; `LayoutsDirectory` [src/Directory.Build.props:L3]; workflow steps [.github/workflows/cicd.yml:L34-118]; layout builder [src/bflat/bflat.csproj:L185-250].*

![Target level 1 building blocks (Proposal): Entra ID, API Management, submission service, compile Job, layout image, build agents, artifact mirror, Blob Storage, Key Vault, Azure Monitor and the network controls, with the existing Z1 upstream services reached only through the firewall](img/building-block-view-level1-target.png)

*Basis: Proposal; Z1 upstream services existing (request: target architecture). The blocks are those of [§5.4](#54-target-building-blocks-proposal).*

The table lists the twelve as-is building blocks with their locations; every cell is observed in code at its citation.

| Building block | Responsibility | Dependencies |
| --- | --- | --- |
| **CLI host** (`src/bflat/Program.cs`, `src/bflat/CommandBase.cs`) | Launcher re-exec [src/bflat/Program.cs:L32-42], root command and verbs [src/bflat/Program.cs:L46-85], release-build error boundary around `parser.Invoke` [src/bflat/Program.cs:L87-100], verb adapter [src/bflat/CommandBase.cs:L21-26] | System.CommandLine [src/bflat/bflat.csproj:L36] |
| **Option catalogue** (`src/bflat/CommonOptions.cs`) | Shared options [src/bflat/CommonOptions.cs:L26-74], output naming [src/bflat/CommonOptions.cs:L76-87], `HomePath` [src/bflat/CommonOptions.cs:L89], input, reference and resource discovery [src/bflat/CommonOptions.cs:L91-141] | `BFLAT_HOME`, `ref/` [src/bflat/CommonOptions.cs:L89-120] |
| **C# front end** (`src/bflat/ILBuildCommand.cs`) | `CSharpCompilation` with predefined symbols and output kind [src/bflat/ILBuildCommand.cs:L131-247]; the `build-il` verb [src/bflat/ILBuildCommand.cs:L62-129] | Roslyn [src/bflat/bflat.csproj:L35] |
| **Native compilation engine** (`src/bflat/BuildCommand.cs`) | Type system, policies, optional scanner, RyuJIT object file, exports file [src/bflat/BuildCommand.cs:L333-797] | BFlat.Compiler [src/bflat/bflat.csproj:L34] |
| **Type-system bridge** (`src/bflat/BflatTypeSystemContext.cs`) | In-memory PE and PDB registered as the compiled module [src/bflat/BflatTypeSystemContext.cs:L29-46] | Memory-mapped files, `PEReader` [src/bflat/BflatTypeSystemContext.cs:L17-19] |
| **Interop policy** (`src/bflat/ConfigurablePInvokePolicy.cs`) | Direct versus lazy P/Invoke [src/bflat/ConfigurablePInvokePolicy.cs:L19-79], [src/bflat/ConfigurablePInvokePolicy.cs:L142-171] | `-i` entries and `WindowsAPIs.txt` [src/bflat/BuildCommand.cs:L488-508] |
| **ISA configurator** (`src/bflat/InstructionSetHelpers.cs`) | Target-architecture parsing and `-m` instruction-set configuration, including `native` [src/bflat/InstructionSetHelpers.cs:L20-315] | `jitinterface_<arch>` [src/bflat/InstructionSetHelpers.cs:L88-96] |
| **Link and symbol stage** (`src/bflat/BuildCommand.cs`) | `lld` command lines [src/bflat/BuildCommand.cs:L800-1038], intermediate cleanup and `.dwo` split [src/bflat/BuildCommand.cs:L1040-1066] | `bin/lld`, `bin/llvm-objcopy`, `lib/` [src/bflat/BuildCommand.cs:L806-812], [src/bflat/BuildCommand.cs:L1051-1056] |
| **ZeroLib** (`src/zerolib/`) | GC-less, exception-less `System.*` subset for Windows, Linux and UEFI [src/zerolib/README.md:L1-8] | OS and firmware APIs: kernel32, libSystem.Native, UEFI Boot Services [src/zerolib/Internal/Stubs.cs:L137-159] |
| **Layout builder** (`src/bflat/bflat.csproj`) | Download, extraction, self-hosting and ZeroLib builds [src/bflat/bflat.csproj:L98-256] | .NET SDK, GitHub Packages, GitHub Releases [BUILDING.md:L3-5], [src/bflat/bflat.csproj:L13-17] |
| **debloat** (`src/debloat/Program.cs`) | Merges per-architecture assemblies whose normalised bytes are identical [src/debloat/Program.cs:L26-98] | `System.Reflection.Metadata` [src/debloat/Program.cs:L21-22] |
| **Test harness** (`src/bflat.Tests/`) | Compiles and runs a snippet with a layout compiler [src/bflat.Tests/BflatCompilation.cs:L26-63], [src/bflat.Tests/BflatCompilationResult.cs:L9-32] | xUnit [src/bflat.Tests/bflat.Tests.csproj:L8-17], `layouts/` [src/bflat.Tests/BflatCompilation.cs:L65-86] |

### 5.2 Level 2

**Basis:** Observed in code (as-is diagram and paragraph); Proposal (target diagram and paragraph).

![As-is level 2 inside the bflat compiler process: CLI host, option catalogue, C# front end, type-system bridge, native compilation engine with interop policy and ISA configurator, link and symbol stage spawning lld and llvm-objcopy, and PerfWatch timing each phase](img/building-block-view-level2-as-is.png)

*Basis: Observed in code. Blocks as in the §5.1 table; phase names [src/bflat/Program.cs:L44], [src/bflat/BuildCommand.cs:L224], [src/bflat/BuildCommand.cs:L240], [src/bflat/BuildCommand.cs:L255], [src/bflat/BuildCommand.cs:L657], [src/bflat/BuildCommand.cs:L766], [src/bflat/BuildCommand.cs:L1036], [src/bflat/BuildCommand.cs:L1058].*

Inside the compiler process, the CLI host builds the parser [src/bflat/Program.cs:L81-85] and hands the chosen verb to a `CommandBase` handler [src/bflat/CommandBase.cs:L21-26]. The option catalogue resolves inputs, references and resources [src/bflat/CommonOptions.cs:L91-141], and the C# front end builds the `CSharpCompilation` [src/bflat/ILBuildCommand.cs:L131-247]. For `build`, the type-system bridge registers the in-memory PE as the compiled module [src/bflat/BflatTypeSystemContext.cs:L29-46]; the native compilation engine, configured by the ISA configurator [src/bflat/BuildCommand.cs:L308-311] and the interop policy [src/bflat/BuildCommand.cs:L508], writes the object file [src/bflat/BuildCommand.cs:L764-768]; and the link and symbol stage runs `lld` and, when requested, `llvm-objcopy` [src/bflat/BuildCommand.cs:L1036-1066]. `PerfWatch` is the phase timer: each phase is wrapped in a `PerfWatch`, which prints a timing line only when timing is enabled [src/bflat/PerfWatch.cs:L20-50]. The canonical pipeline narrative is the [Data flows](../../src/bflat/README.md#data-flows) section of the compiler README.

![Target level 2 (Proposal): inside the submission service, endpoints, validation, manifest creation, Job creation and reads through a namespace-scoped Role, status records and artifact listing; inside a compile Job pod, the stage init container, bflat as the main container's entry process with its lld and llvm-objcopy children, the emptyDir work root and the publish step](img/building-block-view-level2-target.png)

*Basis: Proposal (request: target architecture); field mapping, Role and identities as in [§6.4](#64-compile-job-lifecycle-on-aks-proposal) and [§7.3](#73-placement-and-exposure).*

Proposal: the submission service has six parts. The endpoints receive requests that API Management has validated; validation applies the accepted target combinations, the option shape rules and allowlist, the caller storage scope and the size limit ("to be defined"); manifest creation records the accepted `.cs` blob names, version IDs and sizes; Job creation and reads use a namespace-scoped service account whose Role on `compile-jobs` allows creating, getting, listing, watching and deleting Jobs and getting Pods; status records are written before a Job is deleted; and artifact listing reads the output paths. Proposal: inside a compile Job pod, the stage init container copies exactly the manifest's blob versions into `src/` of the `emptyDir` work root; bflat runs as the main container's entry process with `src/` as its working directory and service-owned options, writes the `-o` output and its intermediates into `out/`, and spawns `lld` and, when requested, `llvm-objcopy`; the publish step copies only the publishable files from `out/` to the Job's output path, by a mechanism not yet selected ([R-33](#r-33)).

### 5.3 Interfaces

**Basis:** Observed in code.

Each contract cell states the interface's contract; the citations show where it is provided and where it is required. No OpenAPI column appears, because the repository has no network API [`git ls-tree -r --name-only 5c2a614`: no OpenAPI document].

| Interface | Contract or location | Provided by (code) | Required by (code) |
| --- | --- | --- | --- |
| CLI | `build` and `build-il`, each taking a file list and options; root `--info` and `-v`; `@file` response files, as used by the self-compile [src/bflat/bflat.csproj:L220-225]. The exit code is 0 on success, 1 on compile errors, or a child tool's code ([§8.2](#82-error-handling-and-exit-codes)) | [src/bflat/Program.cs:L46-85], [src/bflat/BuildCommand.cs:L93-132], [src/bflat/ILBuildCommand.cs:L40-60] | [src/bflat/bflat.csproj:L209-225], [src/bflat.Tests/BflatCompilation.cs:L31-47] |
| Environment variables | Five optional names that relocate or extend the toolchain, or enable timings; unset means the layout defaults ([§8.5](#85-configuration)) | None in the repository; set by the invoker | [src/bflat/CommonOptions.cs:L89], [src/bflat/BuildCommand.cs:L355], [src/bflat/BuildCommand.cs:L806], [src/bflat/BuildCommand.cs:L1051], [src/bflat/PerfWatch.cs:L25] |
| Layout contract | Under the home path: `ref/*.dll`, the reference assemblies, with `zerolib.dll` used only for `--stdlib:zero`; `lib/<os>/<arch>[/<libc>]`, the target libraries, which must exist unless `BFLAT_LIB` is set; `bin/lld` and `bin/llvm-objcopy`; and `WindowsAPIs.txt` at the root for Windows targets | [src/bflat/bflat.csproj:L123-183], [src/bflat/bflat.csproj:L227-249] | [src/bflat/CommonOptions.cs:L99-120], [src/bflat/BuildCommand.cs:L352-406], [src/bflat/BuildCommand.cs:L492], [src/bflat.Tests/BflatCompilation.cs:L65-86] |
| `lld` invocation | One synchronous child process with a target-specific command line, `-flavor link` for PE and EFI and `-flavor ld` for ELF, followed by the `--ldflags` values [src/bflat/BuildCommand.cs:L818-1020]. Its exit code becomes bflat's [src/bflat/BuildCommand.cs:L1037], [src/bflat/BuildCommand.cs:L1068]; there is no timeout, and its output is not captured [src/bflat/BuildCommand.cs:L1024-1034] | The `compiler-<host>` blob [src/bflat/bflat.csproj:L134-146] | [src/bflat/BuildCommand.cs:L815-1037] |
| `llvm-objcopy` invocation | Three passes, `--only-keep-debug`, `--strip-debug --strip-unneeded` and `--add-gnu-debuglink`, run only after `lld` returns 0, for Linux targets with `--separate-symbols`; only pass 1's code is checked ([TS-1](#ts-1)) | The same `compiler-<host>` blob [src/bflat/bflat.csproj:L134-146] | [src/bflat/BuildCommand.cs:L1044-1064] |
| `jitinterface_<arch>` | A native library in the application directory, loaded only for `-m native` on the same architecture, which reports the host CPU's instruction sets | `bflat-compiler-native-<host>` [src/bflat/bflat.csproj:L123-132] | [src/bflat/InstructionSetHelpers.cs:L78-96] |
| Exports files | Written only for shared libraries: a `.def` module-definition file for Windows, or a version-script `.txt` for Linux, listing the non-hidden unmanaged entry points; deleted best-effort after linking [src/bflat/BuildCommand.cs:L1041-1042] | [src/bflat/BuildCommand.cs:L770-782] | [src/bflat/BuildCommand.cs:L853-859], [src/bflat/BuildCommand.cs:L960-969] |
| C ABI of produced binaries | Exported unmanaged entry points; direct imports bound at link time, and lazy imports resolved on first call [src/bflat/BuildCommand.cs:L488-508], [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L24-68]; the entry point is `EfiMain` for UEFI, `__managed__Main` for Zero and None executables, or `wmainCRTStartup` with the bootstrapper for DotNet on Windows [src/bflat/BuildCommand.cs:L839-848]. Linux executables set `main` to `__managed__Main` for non-DotNet libraries [src/bflat/BuildCommand.cs:L934-935] | [src/bflat/BuildCommand.cs:L839-848], [src/zerolib/Internal/Startup.Efi.cs:L32-39] | OS loaders, firmware and foreign callers outside the repository; the in-repository example is [samples/DynamicLibrary/libraryconsumer.cs] |

### 5.4 Target Building Blocks (Proposal)

**Basis:** Proposal; Assumption (role names).

| Building block | Responsibility | Dependencies |
| --- | --- | --- |
| API Management | Proposal: internal virtual network mode; JWT validation, role checks, the per-caller rate limit ("to be defined"), routing to the submission service, and gateway-generated error bodies | Proposal: Entra ID token validation; the submission service |
| Submission service | Proposal: .NET 10 ASP.NET Core minimal API; request validation, manifest creation, Job creation and reads, status records and artifact listing | Proposal: Kubernetes API through a namespace-scoped Role; Blob Storage; API Management as its only caller |
| Compile Job | Proposal: one Job per accepted request running the unchanged bflat, with a stage init container, a publish step, a Job-wide deadline ("to be defined") and no retry | Proposal: layout image; Blob Storage; the Job's workload identity for stage and publish |
| Layout image | Proposal: one image per host and bflat version, holding the layout, setting `BFLAT_HOME` and invoking bflat through its real binary path | Proposal: build agents; ACR |
| Build agents and self-hosted runners | Proposal: run the mirror job, `BuildLayouts`, `debloat` and the image push, in the build-agents namespace | Proposal: Azure Firewall egress; Key Vault; Blob Storage; ACR |
| Artifact mirror | Proposal: quarantine path, SHA-256 digests recorded under change control, and approved ZIPs and packages held in Blob Storage ([§6.5](#65-cd-release-flow-proposal)) | Proposal: existing Z1 upstream services through the allowlist; NYPA approver |
| Blob Storage | Proposal: versioned inputs, outputs, manifests, status records and the mirror, reached only through private endpoints | Proposal: private endpoints and private DNS zones; identity-based access |
| Key Vault with workload identity | Proposal: holds the GitHub credential with package read access; workloads read secrets through workload identity, with no clear text at rest | Proposal: AKS workload identity; private endpoint |
| Azure Monitor with Log Analytics | Proposal: container logs, phase-line duration metrics and design-level alert rules ([§8.3](#83-observability)) | Proposal: the node's log agent; ingestion endpoints "to be defined" |
| Azure Firewall with network policies and private endpoints | Proposal: FQDN egress allowlist for build agents, pod isolation by network policy, and private endpoints for Blob Storage, ACR and Key Vault | Proposal: Azure CNI with network policies; private DNS zones |
| Entra ID | Proposal: caller tokens for the NYPA tenant. Assumption: the roles are named `compile.submit` and `compile.read` (reason: the request names them as assumptions for NYPA to confirm (request: Proposed submission API contract)) | Proposal: API Management JWT validation |

### 5.5 Proposed Submission API Contract (Proposal)

**Basis:** Proposal (verbatim request content).

Proposal: not built; no OpenAPI document is exported. The contract below is reproduced verbatim (request: Proposed submission API contract); the implementation rules that map it onto Kubernetes and bflat are in [§6.4](#64-compile-job-lifecycle-on-aks-proposal).

> PROPOSED SUBMISSION API CONTRACT (PROPOSAL, NOT IN THE REPOSITORY)
>
> The repository has no network API. Everything below is a design-level proposal for the thin service behind Azure API Management. It is not built, no OpenAPI document is exported for it, and the chapters must label it as proposed. All endpoints share these rules:
>
> - **Auth:** OAuth 2.0 bearer token issued by Microsoft Entra ID and validated at API Management by a JWT validation policy. The role claim `compile.submit` is required to submit and `compile.read` to read. Both role names are assumptions for NYPA to confirm.
> - **Format:** JSON requests and responses over HTTPS, base path `/v1`.
> - **Rate limit:** per-caller limit enforced at API Management, value "to be defined".
> - **Error body for every non-2xx status:** `{ "error": string (code), "message": string }`.
>
> | Method and path | Request | Success response | Error cases and triggers |
> | --- | --- | --- | --- |
> | POST /v1/compile-jobs | JSON body. Required: sourceUri (string, a blob path in the private input storage), targetOs (windows, linux, uefi), targetArch (x64, arm64, x86). Optional: libc (glibc, bionic; only with linux), options (array of strings from an allowlist of bflat build options). Field names are mapped to bflat's own option names by the run's plan. | 202 Accepted: { jobId, state: "Queued", statusUrl } | 400 unsupported target combination (only the six library targets and UEFI are accepted) or option outside the allowlist, because bflat itself does not validate --libc; 401 missing or invalid token; 403 token lacks compile.submit or sourceUri is outside the caller's storage scope; 413 sources larger than the limit "to be defined"; 429 rate limit exceeded, with Retry-After; 503 the cluster cannot create the Job. |
> | GET /v1/compile-jobs/{jobId} | Path parameter jobId (string). | 200 OK: { jobId, state (Queued, Running, Succeeded, Failed, TimedOut), exitCode (integer, the bflat exit code passed through, present when finished), startedAt, finishedAt (ISO 8601 UTC) } | 401; 403 token lacks compile.read; 404 unknown jobId. |
> | GET /v1/compile-jobs/{jobId}/artifacts | Path parameter jobId. | 200 OK: array of { name, kind (binary, dwo, diagnostics), blobUri, sizeBytes } | 401; 403; 404 unknown jobId; 409 job not yet in a finished state. |
>
> Out of this proposal: job cancellation, webhooks, multi-tenant quotas and any Azure Government availability claim ("to be verified with NYPA").

## 6. Runtime View

**Basis:** Observed in code (§6.1 to §6.3); Proposal, with Assumption and observed bflat option citations (§6.4, §6.5).

### 6.1 bflat build

**Basis:** Observed in code.

![As-is sequence of bflat build: the invoker runs bflat build; the engine creates and emits the C# compilation, returns 1 on compile errors, otherwise hands the IL to the type system, optionally scans, writes the object file and an exports file for shared libraries, returns 0 with -c, or runs lld, deletes the intermediates and, for Linux targets with --separate-symbols, runs three llvm-objcopy passes before returning the exit code](img/sequence-build-as-is.png)

*Basis: Observed in code. Emit [src/bflat/BuildCommand.cs:L250-271]; scanner [src/bflat/BuildCommand.cs:L622-667]; object and exports files [src/bflat/BuildCommand.cs:L749-782]; `-c` [src/bflat/BuildCommand.cs:L794-797]; link and cleanup [src/bflat/BuildCommand.cs:L1036-1042]; symbol split [src/bflat/BuildCommand.cs:L1044-1066].*

The canonical step-by-step description is the [Data flows](../../src/bflat/README.md#data-flows) section of the compiler README; the steps, in order:

1. Options and inputs are resolved: with no file list, every `*.cs` under the current directory is compiled, and references come from the layout [src/bflat/CommonOptions.cs:L91-141].
2. Roslyn emits the IL assembly into a `MemoryStream`; on compile errors the error diagnostics go to stderr and `Handle` returns 1 [src/bflat/BuildCommand.cs:L250-271].
3. The emitted module is handed to the type system through an anonymous memory-mapped file [src/bflat/BflatTypeSystemContext.cs:L29-46].
4. The IL provider chain and the feature switches are set up [src/bflat/BuildCommand.cs:L414-417], [src/bflat/BuildCommand.cs:L510-571].
5. Only when optimizing, the IL scanner runs [src/bflat/BuildCommand.cs:L622-667].
6. RyuJIT writes the object file beside the output [src/bflat/BuildCommand.cs:L749-768].
7. Only for shared libraries, the exports file is written [src/bflat/BuildCommand.cs:L770-782].
8. With `-c`, `Handle` returns 0 and keeps the intermediates [src/bflat/BuildCommand.cs:L794-797].
9. Otherwise `lld` runs [src/bflat/BuildCommand.cs:L1036-1038], followed by best-effort deletion of the object and exports files [src/bflat/BuildCommand.cs:L1040-1042].
10. Only after `lld` returns 0, for Linux targets with `--separate-symbols`, three `llvm-objcopy` passes run [src/bflat/BuildCommand.cs:L1044-1066], and the exit code is returned [src/bflat/BuildCommand.cs:L1068].

### 6.2 Layout Bootstrap

**Basis:** Observed in code; Assumption (nuget.org restore).

![As-is sequence of the layout bootstrap: dotnet build -t:BuildLayouts restores packages, downloads release ZIPs when absent, builds bflat on the .NET runtime and extracts the SDK host's layout, then for each of four hosts extracts the archives, self-compiles bflat and builds ZeroLib eight times; in CI, debloat, the symbol split and the archives follow](img/sequence-layout-bootstrap-as-is.png)

*Basis: Observed in code; the nuget.org restore is an assumption. [src/bflat/bflat.csproj:L98-256], [.github/workflows/cicd.yml:L34-74].*

1. A developer or CI step runs `dotnet build src/bflat/bflat.csproj -t:BuildLayouts` [BUILDING.md:L43].
2. `BuildLayouts` depends on the SDK `Build` [src/bflat/bflat.csproj:L188]. Restore runs first: BFlat.Compiler [src/bflat/bflat.csproj:L34] comes from GitHub Packages [BUILDING.md:L5-22]. Assumption: the other packages come from nuget.org (reason: the repository configures only the GitHub Packages source, so the SDK's default source supplies the rest).
3. The download targets run after `CollectPackageReferences` [src/bflat/bflat.csproj:L101-121], and `CreateCompilerLayout` runs through `BuildDependsOn` [src/bflat/bflat.csproj:L254-256], extracting the SDK host's layout so that the SDK-built bflat can run.
4. Per host [src/bflat/bflat.csproj:L185-207]: the downloads are skipped while the versioned ZIP exists [src/bflat/bflat.csproj:L103]; extraction is guarded by semaphores [src/bflat/bflat.csproj:L123-183]; bflat compiles itself through `runbflat.rsp` [src/bflat/bflat.csproj:L209-225]; and eight `build-il` runs build ZeroLib [src/bflat/bflat.csproj:L227-249].
5. In CI only: `debloat`, the symbol split and the archives [.github/workflows/cicd.yml:L40-74].

The outer `BuildLayouts` semaphore is declared but never created, so MSBuild never skips the target as up to date on it ([TS-5](#ts-5)).

### 6.3 Link Failure with Exit-Code Passthrough

**Basis:** Observed in code.

![As-is sequence of a link failure: the invoker runs bflat build; bflat writes the object file and, for a shared library, the exports file, starts lld and waits with no timeout; lld returns non-zero; bflat attempts to delete the intermediates, ignoring failures, skips llvm-objcopy and returns lld's exit code](img/sequence-link-failure-as-is.png)

*Basis: Observed in code. [src/bflat/BuildCommand.cs:L1024-1046], [src/bflat/BuildCommand.cs:L1068].*

1. A generic invoker, a developer shell, a build script or a CI step, runs bflat, which starts `lld` and waits with no timeout [src/bflat/BuildCommand.cs:L1024-1037].
2. `lld` returns a non-zero code; bflat attempts to delete the object file and the exports file, ignoring any failure [src/bflat/BuildCommand.cs:L1040-1042].
3. `llvm-objcopy` is skipped, because its condition requires an exit code of 0 [src/bflat/BuildCommand.cs:L1044-1046].
4. bflat returns `lld`'s code unchanged to the invoker [src/bflat/BuildCommand.cs:L1068].

### 6.4 Compile Job Lifecycle on AKS (Proposal)

**Basis:** Proposal; Assumption; Observed in code (bflat option citations).

![Target sequence of the compile Job lifecycle (Proposal): gateway rejections 401, 403 and 429; service rejections 400, 403, 413 and 503; admission with a manifest and 202 Queued; staging, bflat and publication branches ending TimedOut, Failed or Succeeded; the terminal record written before the Job is deleted; caller-scoped status and artifact reads](img/sequence-job-lifecycle-target.png)

*Basis: Proposal (request: Proposed submission API contract); state precedence and rules as below; Kubernetes Job semantics [6].*

Proposal: the service creates one Kubernetes Job per accepted request, with `backoffLimit` 0 and restart policy `Never`, so a failure is not retried, and `activeDeadlineSeconds` ("to be defined") bounds the whole Job from Job start [6]. Kubernetes can occasionally start a Job's program twice even so [6], which is [R-32](#r-32). Proposal: the Job, not the caller, sets `BFLAT_TIMINGS=1` (the request's literal) and `BFLAT_HOME` in the bflat container's environment.

Proposal: implementation mapping defined in the plan; not part of the contract. The rules below map the verbatim contract of [§5.5](#55-proposed-submission-api-contract-proposal) onto Kubernetes and bflat.

**Field mapping (Proposal).** The mechanism cells are Proposal; the declaration cells are observed in code.

| Contract field | bflat option or mechanism | Option declared at | Note |
| --- | --- | --- | --- |
| `sourceUri` | Proposal: no bflat option. The service resolves the prefix into a manifest of blob versions, the stage step copies exactly those versions into `src/`, and bflat runs with `src/` as its working directory and no file list, so every `*.cs` under it is compiled | [src/bflat/CommonOptions.cs:L68], [src/bflat/CommonOptions.cs:L91-97] | Proposal: acceptance and staging rules below |
| `targetOs` | Proposal: `--os` with the same values `windows`, `linux`, `uefi` | [src/bflat/BuildCommand.cs:L72-75]; parsed at [src/bflat/BuildCommand.cs:L195-205] | |
| `targetArch` | Proposal: `--arch` with the same values `x64`, `arm64`, `x86` | [src/bflat/BuildCommand.cs:L68-71]; parsed at [src/bflat/BuildCommand.cs:L184-194] | |
| `libc` | Proposal: `--libc` with `glibc` or `bionic`, only when `targetOs` is `linux` | [src/bflat/BuildCommand.cs:L81] | bflat does not validate it ([TS-4](#ts-4)), so, Proposal, the service rejects other combinations with 400 |
| `options` | Proposal: each accepted entry is passed as one argument token to `bflat build`, in array order, after the service-owned tokens | [src/bflat/BuildCommand.cs:L46-92], [src/bflat/CommonOptions.cs:L26-74] | Proposal: shape rules below; allowlist values "to be defined" ([R-25](#r-25)) |
| (service-owned) | Proposal: `--os`, `--arch` and `--libc` from the fields above; `--target:exe`; `-o:/out/<jobId><suffix>`; `--stdlib:zero` whenever `targetOs` is `uefi`; the container environment, including `BFLAT_HOME` and `BFLAT_TIMINGS` | [src/bflat/CommonOptions.cs:L64-66], [src/bflat/CommonOptions.cs:L45-50], [src/bflat/CommonOptions.cs:L37-39], [README.md:L28] | Proposal: callers cannot set or override these. Intermediates follow `-o` into `out/` [src/bflat/BuildCommand.cs:L764], [src/bflat/BuildCommand.cs:L773] |

**Output naming.** With an explicit `-o`, bflat adds no suffix [src/bflat/BuildCommand.cs:L274-300]. Proposal: the service therefore chooses the suffix, `.exe` for `windows`, `.efi` for `uefi` and none for `linux`, and the base name is the jobId. `--target:exe` fixes the output type, so it no longer depends on whether the sources declare an entry point [src/bflat/BuildCommand.cs:L237-248]. Assumption: a source set without an entry point then fails to compile rather than producing a shared library (reason: Roslyn's missing-entry-point error is external compiler behaviour).

**Accepted combinations.** Proposal: the service accepts `windows` with `x64`, `arm64` or `x86`; `linux` with `x64` or `arm64` and `glibc` (or `libc` omitted); `linux` with `arm64` and `bionic`; and `uefi` with `x64` or `arm64`, matching the layout's library targets and UEFI ZeroLib builds [src/bflat/bflat.csproj:L64-83], [src/bflat/bflat.csproj:L227-247]. Proposal: every other combination is rejected with 400.

**Source acceptance and staging.**

- Proposal: `sourceUri` names a blob prefix in the caller's input container, and the input storage has blob versioning enabled.
- Proposal: before creating a Job, the submission service, under its own identity, checks that the prefix lies inside the caller's storage scope, else 403, the contract's trigger.
- Proposal: it lists the blobs under the prefix and keeps those whose names end in `.cs`; archives are not accepted, and a name that would leave `src/` after normalisation (`..`, an absolute path, a backslash) is out of scope and returns 403.
- Proposal: it sums the sizes, and a total above the limit ("to be defined") returns 413.
- Proposal: it rejects an empty set before any Job is created; the contract defines no status for that case, so the response is open ([R-34](#r-34)).
- Proposal: it writes a manifest listing each accepted blob's name, version ID and size into a control path that callers cannot write.
- Proposal: the stage init container reads exactly the manifest's blob versions with the Job's read identity, writes each into `src/` under its relative name and checks its size against the manifest; a missing version or a size mismatch fails staging, and the Job ends `Failed` without `exitCode`. Later writes to the prefix do not change what the Job compiles.
- Proposal: the Job's work root is its `emptyDir`, holding only `src/` and `out/`; nothing else in the containers is writable, because the root filesystem is read-only, and `out/` receives the `-o` output, bflat's intermediates and the diagnostics files.

**Option shape rules.**

- Proposal: each `options` entry must be one token that exactly matches an allowlisted flag, or an allowlisted flag with a value from a fixed value set; the allowlist values are "to be defined" ([R-25](#r-25)).
- Proposal: these entries are rejected with 400 as "option outside the allowlist": any entry that is not an option, because bflat would treat it as an input file; any entry starting with `@`, a response file; path- or file-bearing options (`-o`, `-r`, `-res`, `--map`); raw linker or binding input (`--ldflags`, `-i`); switch overrides (`--feature`); options that bypass linking or change the output type, `-c` [src/bflat/BuildCommand.cs:L52] and `--target` [src/bflat/CommonOptions.cs:L64-66]; host-dependent code generation, `-m native` [src/bflat/InstructionSetHelpers.cs:L78-96]; and every other service-owned selector (`--os`, `--arch`, `--libc`, `--stdlib`). A name allowlist alone would not prevent these, hence the shape rules.

**Identity, ownership and authorisation.**

- Proposal: API Management validates the token's issuer against the NYPA tenant and its audience against the API (values "to be defined"), then passes the validated `tid` and `oid` claims to the service in dedicated headers, overwriting any client-supplied copies.
- Proposal: the service accepts requests only from API Management's subnet ([§7.3](#73-placement-and-exposure)) and rejects any `tid` other than the NYPA tenant; a Job's owner is the pair (`tid`, `oid`).
- Proposal: the API Management role check authorises the action only. Status and artifact reads compare the caller with the recorded owner, and another caller's Job is reported as the contract's `404 unknown jobId`, without disclosing that it exists.
- Proposal: storage authorisation is granted to identities, independently of the API roles. The submission service may list and read metadata on input paths, write manifests and status records, and list output paths; the Job may read the manifest's input versions and write its own output path; callers may write their own input path, and read their own output path only under the conditional read path ([R-35](#r-35)). The caller scope mapping and its granularity are "to be defined" ([R-36](#r-36)).

**Error bodies.** Proposal: API Management policies return 401, 403 (missing role) and 429 with the contract's body `{ "error", "message" }`, and 429 also with `Retry-After`; the service returns the same body for 400, 403 (scope), 404, 409, 413 and 503. Proposal: the rate limit is applied to `POST /v1/compile-jobs`, which lists 429; the shared rule reads as covering every endpoint, but the GET rows list no 429, so whether and how GET requests are limited is unresolved against the verbatim contract ([R-34](#r-34)), and no status is added.

**Stage, run and publish.** Proposal: the stage step is an init container, so it completes before bflat starts; bflat is the main container's entry process, so a bflat exit is the container's terminated exit code. Proposal: publication must run after bflat exits; its mechanism is not selected ([R-33](#r-33)), so every outcome below that depends on publication is conditional on R-33.

**State precedence (Proposal; authoritative for this section, [§8.2](#82-error-handling-and-exit-codes) and the sequence diagram).** The service derives the state from the Job's conditions and the bflat container's state, and the first matching case wins:

1. Proposal: `TimedOut` when the Job has the `DeadlineExceeded` condition [6]. This covers a Job that never started bflat within the deadline, a bflat run killed by it, and a deadline reached during publication after bflat exited; `exitCode` is present only in the last case.
2. Proposal: `Failed` with `exitCode` when bflat exited non-zero.
3. Proposal: `Failed` with `exitCode` 0 when bflat exited 0 and publication failed; the artifacts may be partial.
4. Proposal: `Failed` without `exitCode` when the pod failed before bflat started, for example a staging failure, or the bflat container was terminated without a process exit, for example `OOMKilled`.
5. Proposal: `Succeeded` when bflat exited 0 and publication completed.
6. Proposal: `Running` when bflat has started and no case above applies, including while publication runs.
7. Proposal: `Queued` when the Job exists and bflat has not started: scheduling, image pull or staging.

**Field rules.**

- Proposal: `exitCode` is the bflat container's exit code, reported only when the container ended by process exit. A termination by the kernel or the kubelet is not a bflat exit code, and a Kubernetes failure reason is never reported as one; a signal-induced code cannot always be told apart from a genuine exit code ([R-34](#r-34)). Where bflat did not exit, the field is omitted rather than invented.
- Proposal: `startedAt` is the bflat container's start time and is omitted when bflat never started ([R-34](#r-34)); `finishedAt` is the time the terminal state was reached; both are ISO 8601 UTC.

**Persistence.** Proposal: the service watches Jobs and also lists the namespace periodically, so a terminal state is recorded even when no transition was observed. It writes the status record (jobId, owner, state, `exitCode`, timestamps, artifact list) before it deletes the Job, and it is the only party that deletes Jobs; if the write fails, the Job is kept and the write is retried. Proposal: a backstop `ttlSecondsAfterFinished` ("to be defined") bounds retention if the service is down, and a Job the backstop removes before its record is written loses its status ([R-37](#r-37)). Reads use the record, or the live Job before a record exists.

**Artifacts endpoint.** Proposal: it returns 409 until the state is terminal, then lists the publishable files actually published for the Job: the full set for `Succeeded`, and whatever was published, possibly nothing, for `Failed` and `TimedOut`.

**Publishable files and kinds.** Proposal: only these files under `out/` are published; intermediates left by a failed deletion and any other file are not.

- `binary`: Proposal, the `-o` file, `<jobId><suffix>`.
- `dwo`: Proposal, `<jobId><suffix>.dwo`, only for Linux targets when `--separate-symbols` is admitted and `lld` and the first `llvm-objcopy` pass succeed [src/bflat/BuildCommand.cs:L1044-1060].
- `diagnostics`: Proposal, only when `--mstat` is admitted: `.mstat` [src/bflat/BuildCommand.cs:L754] and `.codegen.dgml.xml` [src/bflat/BuildCommand.cs:L672] beside the output, and `.scan.dgml.xml` only when the scanner also ran, which it does when optimizing [src/bflat/BuildCommand.cs:L623], [src/bflat/BuildCommand.cs:L651].
- Not published, Proposal: a `--map` file, because `--map` is excluded, and Windows PDBs, which have no kind ([R-26](#r-26)).

### 6.5 CD Release Flow (Proposal)

**Basis:** Proposal; Observed in code (the as-is hand-off points).

![Target sequence of the CD release flow (Proposal): a runner pod starts the mirror job, which reads the GitHub credential from Key Vault, fetches packages and ZIPs through the firewall allowlist into quarantine and computes digests; the first promotion needs a NYPA approver, later runs compare with the approved record; a mismatch stops promotion and raises an alert; otherwise approved content goes to the Blob mirror, the build agent re-verifies and stages it, runs the unchanged BuildLayouts and debloat, and pushes layout images to ACR](img/sequence-cd-release-target.png)

*Basis: Proposal; the unchanged-build hand-off relies on the download condition [src/bflat/bflat.csproj:L101-121].*

These hand-offs are the single description of the flow; the diagrams and ADRs refer to them.

- **Upstream access.** Proposal: a mirror job on a build agent fetches through the Azure Firewall FQDN allowlist the package restore of the dependency closure and the 21 release ZIPs [src/bflat/bflat.csproj:L85-96], [src/bflat/bflat.csproj:L201-207]. Proposal: the allowlist must also cover the hosts that release downloads redirect to and the GitHub Actions service endpoints the runners need; those host names are "to be verified" ([R-40](#r-40)).
- **GitHub credential.** Today's clear-text registrations authenticate to GitHub Packages, not to Azure [BUILDING.md:L5-22], [.github/workflows/cicd.yml:L30-33]. Proposal: a GitHub credential with package read access is stored in Key Vault; workload identity only authorises the mirror job to read it from Key Vault, and the job still authenticates to GitHub with it. How the credential reaches NuGet without a persisted clear-text file is not selected ([R-39](#r-39)). Build agents that build layouts need no GitHub credential.
- **Restore closure.** Proposal: the mirror job restores the repository's projects against the upstream sources in a quarantine path and collects every package of the resolved dependency closure, not only the direct references [src/bflat/bflat.csproj:L33-37], [src/bflat.Tests/bflat.Tests.csproj:L8-17]. The collection mechanism is "to be defined" ([R-9](#r-9)).
- **First promotion.** Whether upstream publishes digests or signatures is not established by this run ([R-28](#r-28)). Proposal: where it does, they are compared first; either way, the first promotion of a version is authorised by a NYPA approver who reviews the quarantined content and records its SHA-256 digests under change control.
- **Later runs.** Proposal: every later mirror run recomputes the digests and compares them with the approved record. A mismatch blocks promotion: the content stays in quarantine, `BuildLayouts` does not run, and an alert is raised.
- **Mirror store.** Proposal: promoted ZIPs and packages live in a private Blob Storage container. ACR holds only the built layout images; it is not a NuGet feed or a ZIP download endpoint.
- **Hand-off to the unchanged build.** Proposal: before `BuildLayouts`, the agent copies the approved ZIPs into the versioned `DownloadCachePath` file names and re-verifies each against its approved digest. Because the download targets run only when those files are absent [src/bflat/bflat.csproj:L101-121], no upstream download happens. Proposal: restore uses an agent-side NuGet configuration, outside the repository, whose only source is a local folder holding the approved closure, re-verified the same way; the repository's files stay unchanged.
- **Build and publish.** Proposal: `BuildLayouts`, then `debloat` as the workflow runs it today [.github/workflows/cicd.yml:L40-45], then one layout image per host and bflat version, pushed to ACR. Proposal: infrastructure is deployed with Bicep, in design only.

## 7. Deployment View

**Basis:** Observed in code (§7.1, the bflat CLI row of §7.3); Proposal (§7.2, §7.3, §7.4).

### 7.1 As-Is Deployment

**Basis:** Observed in code.

![As-is deployment: a developer workstation holds the unzipped bflat archive on PATH with its layout; a GitHub-hosted ubuntu-latest runner runs the single workflow job that restores from GitHub Packages, downloads release assets, writes layouts for four hosts, uploads artifacts and, in CD mode, creates the draft release](img/deployment-view-as-is.png)

*Basis: Observed in code. [README.md:L36-40], [.github/workflows/cicd.yml:L13-219].*

On a workstation, bflat is installed by unzipping a release archive to a convenient location and adding its root to `PATH`, or on Windows through `winget` [README.md:L36-40]; the archive root holds the binary and the layout it reads [src/bflat/CommonOptions.cs:L89]. The build runs as one job on a GitHub-hosted `ubuntu-latest` runner [.github/workflows/cicd.yml:L13-20]: it registers the package source, builds the layouts, debloats them, splits the Linux symbols, archives and uploads the layouts, runs the tests in CI mode and, in CD mode, tags and creates a draft release with its assets [.github/workflows/cicd.yml:L22-219].

### 7.2 Target Deployment on AKS (Proposal)

**Basis:** Proposal; Z1 upstream services existing.

![Target deployment (Proposal): inside the NYPA Azure virtual network, internal API Management fronts an AKS cluster with a system node pool, Linux x64 and arm64 node pools and the submission, compile-jobs and build-agents namespaces; ACR, Blob Storage and Key Vault sit behind private endpoints, Azure Firewall carries the build agents' egress to the existing Z1 upstream, and Azure Monitor collects container output; a generic delivery-platform block stands apart from the bflat workload](img/deployment-view-target.png)

*Basis: Proposal; Z1 upstream services existing. The delivery-platform block is generic and separate from the bflat workload.*

Proposal: the bflat workload runs in one NYPA Azure virtual network. Internal API Management is the only entry for API calls. The AKS cluster has a system node pool plus Linux x64 and Linux arm64 node pools, and three namespaces: `submission` for the submission service, `compile-jobs` for the compile Job pods, and `build-agents` for the build agents and self-hosted runners. ACR Premium, Blob Storage and Key Vault are reached only through private endpoints with private DNS zones linked to the virtual network, and Azure Firewall carries the build agents' egress to the existing Z1 upstream services through an FQDN allowlist. The node log agent sends container output to Azure Monitor and Log Analytics, and Entra ID issues the caller tokens.

ZeroLib and the UEFI target are output targets of the compile Jobs, not part of the hosting: they define the freestanding programs bflat produces, while bflat itself runs from its layout image on a Linux node pool ([§8.6](#86-zerolib-fail-fast-model)).

The deployment view shows one further element, the generic block "Delivery platform (separate from the bflat workload)". [Omitted: not delivered, because it would cross the platform boundary.]

### 7.3 Placement and Exposure

**Basis:** Observed in code (bflat CLI row); Proposal (every other row).

Each Proposal row describes intended reachability and names the control that permits each path: network policy at pod level, Azure Firewall for virtual-network egress, private endpoints with private DNS zones, and RBAC. No row claims that reachability, name resolution or any Azure Government capability has been verified.

| Element | Runs where | Exposed paths and interfaces | Basis |
| --- | --- | --- | --- |
| bflat CLI | A workstation or a CI runner | No listener; the root command offers only `build`, `build-il` and `--info` [src/bflat/Program.cs:L46-54] | Observed in code |
| Approved callers | NYPA networks connected to the virtual network; connection method "to be defined" | HTTPS to the internal API Management only | Proposal |
| API Management | NYPA Azure virtual network, internal mode | Exposes `/v1/compile-jobs`, `/v1/compile-jobs/{jobId}` and `/v1/compile-jobs/{jobId}/artifacts`, the only inbound path for API calls; forwards the validated caller identity to the submission service only | Proposal |
| Submission service | AKS, namespace `submission` | Inbound only from API Management's subnet (network policy). Egress to cluster DNS; to the AKS API server, whose private endpoint or authorised range is "to be defined", under a Role limited to the `compile-jobs` namespace that allows creating, getting, listing, watching and deleting Jobs and getting Pods (RBAC); to the Entra ID token endpoint for workload identity (Azure Firewall allowlist); and to the Blob private endpoint. Its Blob permissions are listing and reading metadata of the caller's input path, writing manifests and status records, and listing output paths; it neither reads source contents nor writes outputs | Proposal |
| Compile Job pods | AKS, namespace `compile-jobs`, on the Linux x64 or arm64 node pool | No inbound path. Pod egress only to cluster DNS, the Entra ID token endpoint and the Blob private endpoint (network policy). The Job's workload identity can read the input versions its manifest names and write the Job's output path, and the stage and publish steps use it. The bflat container receives no projected token and makes no network call; the mechanism that withholds the token from that container is to be verified ([R-36](#r-36)) | Proposal |
| Image pulls | Each node's kubelet | The kubelet pulls layout images with the cluster's ACR pull identity through the ACR private endpoint (RBAC, private endpoint); a node-level path, outside pod network policy | Proposal |
| Log collection | Each node's monitoring agent | The agent reads container stdout and stderr on the node and sends them to Azure Monitor and Log Analytics, through endpoints on the allowlist or a private link scope, "to be defined" ([R-40](#r-40)); this path is separate from any compiler traffic | Proposal |
| Build agents and runners | AKS, namespace `build-agents` | No inbound path. Egress through Azure Firewall to the allowlisted upstream hosts, the release bases [src/bflat/bflat.csproj:L14], [src/bflat/bflat.csproj:L17] and the package feed [BUILDING.md:L13], nuget.org (assumption) and the runner and redirect hosts of [R-40](#r-40). They reach Key Vault, Blob Storage and ACR through private endpoints under their workload identity (RBAC) | Proposal |
| Blob Storage, ACR and Key Vault | Azure PaaS, attached to the virtual network | Private endpoints only, with private DNS zones linked to the virtual network; public network access is disabled, a setting "to be defined" in Bicep | Proposal |
| Artifact reads by callers | Caller networks, conditional | Only if NYPA accepts it ([R-35](#r-35)) do callers read their own output path through the Blob private endpoint with their own Entra identity (RBAC); otherwise this path does not exist and ingress is gateway-only | Proposal, conditional |
| Delivery platform | Outside the bflat workload | A generic block; nothing further is described | Proposal |

### 7.4 Azure Government Placement (Proposal)

**Basis:** Proposal.

| Service | Proposed role | Region placement | Azure Government availability |
| --- | --- | --- | --- |
| AKS | Cluster for the submission service, compile Jobs and build agents | to be verified with NYPA | to be verified with NYPA |
| ACR Premium | Private registry for the layout images | to be verified with NYPA | to be verified with NYPA |
| Blob Storage | Inputs, outputs, manifests, status records and the mirror | to be verified with NYPA | to be verified with NYPA |
| Key Vault | GitHub credential for the mirror job | to be verified with NYPA | to be verified with NYPA |
| API Management | Internal gateway with JWT validation and rate limiting | to be verified with NYPA | to be verified with NYPA |
| Entra ID | Caller identity and workload identity federation | to be verified with NYPA | to be verified with NYPA |
| Azure Monitor and Log Analytics | Container logs, metrics and alerts | to be verified with NYPA | to be verified with NYPA |
| Azure Firewall | FQDN egress allowlist | to be verified with NYPA | to be verified with NYPA |
| Private endpoints (Private Link) | Private access to Blob Storage, ACR and Key Vault | to be verified with NYPA | to be verified with NYPA |

Azure Government services: Not found in the code; confirm with NYPA.

## 8. Cross-cutting Concepts

**Basis:** Observed in code (as-is concepts); Proposal (target concepts); Assumption (external behaviour cited to References).

### 8.1 Security

**Basis:** Observed in code (zones Z1 to Z4, hardening, feature switches, credentials as-is); Proposal (target zones, credentials target, control mapping).

![As-is security zones: Z1 GitHub-hosted services trusted through TLS and pinned version tags; Z2 build host whose controller controls every layout; Z3 compiler workstation where layout, environment and command line are fully trusted; Z4 target execution protected by the binary's hardening flags](img/security-zones-as-is.png)

*Basis: Observed in code; zone model from the technical specification §6.4.1.2. [src/bflat/bflat.csproj:L13-17], [BUILDING.md:L7-24], [src/bflat/CommonOptions.cs:L89], [src/bflat/BuildCommand.cs:L911].*

![Target security zones (Proposal): callers enter only through Entra ID and API Management; the submission service, the compile Job pods (Z3) and the build agents (Z2) run in separate namespaces; image pulls and log collection are node-level paths; Z1 upstream is reachable only from the build agents through the firewall allowlist; Z4 stays outside the cluster; the caller Blob read path is conditional](img/security-zones-target.png)

*Basis: Proposal; Z1 existing; Z4 unchanged. Paths and identities as in [§7.3](#73-placement-and-exposure).*

**Trust zones (as-is).** The zone model is the technical specification's §6.4.1.2; each row's evidence is observed in code.

| Zone | Contents | Trust assumption | Evidence |
| --- | --- | --- | --- |
| Z1 GitHub-hosted services | GitHub Packages (`bflattened` feed), Releases of `bflattened/runtime` and `bflattened/blobs`, nuget.org (assumption, see [§3.2](#32-technical-context)), Actions artifact storage, Releases API | Trusted through TLS and pinned version tags; content is not checksum-verified | [src/bflat/bflat.csproj:L13-17], [src/bflat/bflat.csproj:L101-121], [.github/workflows/cicd.yml:L75-139] |
| Z2 Build host | Contributor machine or `ubuntu-latest` runner: NuGet configuration with a clear-text token, download cache in `obj/`, `layouts/` | Whoever controls the host controls every layout it builds | [BUILDING.md:L7-24], [.github/workflows/cicd.yml:L18], [.github/workflows/cicd.yml:L33] |
| Z3 Compiler workstation | bflat process, layout (`ref/`, `lib/`, `bin/`), `BFLAT_*` variables, sources, outputs | Layout, environment and command line are fully trusted; bflat has the invoking user's privileges | [src/bflat/CommonOptions.cs:L89], [src/bflat/BuildCommand.cs:L352-395], [src/bflat/BuildCommand.cs:L806-812] |
| Z4 Target execution | Produced executable, shared library or `.efi` image; OS loader; libraries in the executable's directory; UEFI firmware | Protected by the binary's hardening flags; the executable's directory is on the library search path | [src/bflat/BuildCommand.cs:L911], [src/bflat/BuildCommand.cs:L957-958], [src/bflat/BuildCommand.cs:L975-976] |

**Target zones.** Proposal: Z1 stays the existing upstream and is reachable only from the build agents through the FQDN allowlist; Z2 becomes the `build-agents` namespace with workload identity; Z3 becomes the compile Job pods, with no inbound path, pod egress only to cluster DNS, the Entra ID token endpoint and the Blob private endpoint (used by the stage and publish steps, not by bflat), `BFLAT_HOME` fixed in the image and no caller-set environment; Z4 is unchanged and outside the cluster. Proposal: callers enter only through Entra ID and API Management, and the caller Blob read path exists only if NYPA accepts it ([R-35](#r-35)).

**Hardening of produced binaries (as-is), with its actual scope.**

- Linux (ELF) outputs, executables and shared libraries alike, link with `-z now -z relro -z noexecstack` [src/bflat/BuildCommand.cs:L911] and `-rpath "$ORIGIN"` [src/bflat/BuildCommand.cs:L958].
- Linux executables link with `-pie` unless `--no-pie` is given [src/bflat/BuildCommand.cs:L970-976].
- Windows executables (`Exe`, `WinExe`) on non-ARM64 targets link with `/fixed` only when `--no-pie` is requested [src/bflat/BuildCommand.cs:L843-851]; UEFI images take the separate `EfiMain` branch [src/bflat/BuildCommand.cs:L839-842].
- Zero and None builds emit no GS cookies [src/bflat/BuildCommand.cs:L326].

**Feature switches (as-is).** Every build starts from 24 fixed feature-switch defaults [src/bflat/BuildCommand.cs:L510-536]. A `--feature Name=value` entry overrides a switch, but any value other than lowercase `false` enables it ([TS-3](#ts-3)), and malformed entries are dropped silently ([TS-9](#ts-9)) [src/bflat/BuildCommand.cs:L555-564].

**Credentials.** As-is, the contributor setup stores a GitHub personal access token under the `ClearTextPassword` key of an untracked `nuget.config` [BUILDING.md:L15-24], and the workflow registers `secrets.GITHUB_TOKEN` with `--store-password-in-clear-text` [.github/workflows/cicd.yml:L33]. Proposal: callers use Entra ID tokens, workloads use workload identity, and the one remaining GitHub credential is held in Key Vault ([§6.5](#65-cd-release-flow-proposal), [R-39](#r-39)). Credentials are named here, never valued.

**Control mapping.** The controls are named with their official titles [4], [5]. Each Mapping cell says "supports" and nothing stronger.

| Control | Design element (Proposal) | Mapping | As-is |
| --- | --- | --- | --- |
| NIST SP 800-53 AC-3 Access Enforcement | Proposal: API Management JWT validation with the `compile.submit` and `compile.read` roles; caller-scoped Job lookup ([§6.4](#64-compile-job-lifecycle-on-aks-proposal)); the namespace-scoped Role of the submission service | supports | Not found in the code; confirm with NYPA |
| NIST SP 800-53 AC-4 Information Flow Enforcement | Proposal: network policies; Azure Firewall FQDN allowlist; private endpoints | supports | Not found in the code; confirm with NYPA |
| NIST SP 800-53 AU-2 Event Logging; AU-12 Audit Record Generation | Proposal: API Management request logs, Kubernetes audit logs and container logs in Log Analytics | supports | Not found in the code; confirm with NYPA |
| NIST SP 800-53 CM-2 Baseline Configuration | Proposal: one layout image per bflat version; Bicep definitions | supports | Not found in the code; confirm with NYPA |
| NIST SP 800-53 CM-3 Configuration Change Control | Proposal: CD flow; checksum digests under change control | supports | Not found in the code; confirm with NYPA |
| NIST SP 800-53 CM-7 Least Functionality | Proposal: option allowlist and shape rules; service-owned `--os`, `--arch`, `--libc`, `--stdlib`, `--target`, `-o` and environment; no inbound path to Jobs | supports | Not found in the code; confirm with NYPA |
| NIST SP 800-53 IA-2 Identification and Authentication (Organizational Users) | Proposal: Microsoft Entra ID for callers | supports | Not found in the code; confirm with NYPA |
| NIST SP 800-53 IA-5 Authenticator Management | Proposal: Key Vault with workload identity; no clear-text credential at rest | supports | Not found in the code; confirm with NYPA |
| NIST SP 800-53 SC-7 Boundary Protection | Proposal: internal API Management; Azure Firewall; private endpoints; zones Z1 to Z4 | supports | Not found in the code; confirm with NYPA |
| NIST SP 800-53 SC-8 Transmission Confidentiality and Integrity | Proposal: HTTPS to API Management; TLS to private endpoints | supports | Not found in the code; confirm with NYPA |
| NIST SP 800-53 SC-28 Protection of Information at Rest | Proposal: private Blob Storage with caller-scoped paths; encryption settings "to be defined" | supports | Not found in the code; confirm with NYPA |
| NIST SP 800-53 SI-7 Software, Firmware, and Information Integrity | Proposal: checksum verification before promotion; immutable layout images | supports | Not found in the code; confirm with NYPA |
| NIST SP 800-53 SR-3 Supply Chain Controls and Processes; SR-4 Provenance | Proposal: mirror with recorded digests and pinned versions | supports | Not found in the code; confirm with NYPA |
| NERC CIP-005 Cyber Security — Electronic Security Perimeter(s) | Proposal: internal API Management, Azure Firewall and private endpoints as the electronic security perimeter | supports | Not found in the code; confirm with NYPA |
| NERC CIP-007 Cyber Security — System Security Management | Proposal: no inbound path to Jobs; node image patching "to be defined" | supports | Not found in the code; confirm with NYPA |
| NERC CIP-010 Cyber Security — Configuration Change Management and Vulnerability Assessments | Proposal: CD flow, Bicep and digest change control | supports | Not found in the code; confirm with NYPA |
| NERC CIP-011 Cyber Security — Information Protection | Proposal: private, caller-scoped Blob Storage | supports | Not found in the code; confirm with NYPA |
| NERC CIP-013 Cyber Security — Supply Chain Risk Management | Proposal: upstream mirror with checksums | supports | Not found in the code; confirm with NYPA |

Applicability of each control to this system is to be confirmed with NYPA. This mapping does not claim compliance with NERC CIP, NIST SP 800-53 or FedRAMP. The security gaps are listed in chapter 11: [TS-13](#ts-13), [TS-17](#ts-17), [TS-19](#ts-19) to [TS-26](#ts-26), [R-9](#r-9), [R-10](#r-10), [R-25](#r-25), [R-28](#r-28) and [R-36](#r-36).

### 8.2 Error Handling and Exit Codes

**Basis:** Observed in code (process exit codes); Proposal (Job terminal reasons and contract states).

Three things are kept apart, and the target design must not conflate them:

- **Process exit codes (observed in code).** bflat returns 0 on success or with `-c`; 1 for Roslyn errors, for a missing library directory, or for an exception caught around `parser.Invoke` in release builds; the `lld` code, passed through; the first `llvm-objcopy` pass's code; the launcher's child code after a symlinked launch; and the codes the System.CommandLine parser defines [src/bflat/BuildCommand.cs:L259-271], [src/bflat/BuildCommand.cs:L390-394], [src/bflat/BuildCommand.cs:L794-797], [src/bflat/BuildCommand.cs:L1036-1068], [src/bflat/Program.cs:L32-42], [src/bflat/Program.cs:L81-100].
- **Job terminal reasons (Proposal).** Kubernetes conditions such as `DeadlineExceeded` and pod failure reasons such as `OOMKilled` [6]; these are not bflat exit codes and are never reported as one.
- **Contract state precedence (Proposal).** `Queued`, `Running`, `Succeeded`, `Failed` and `TimedOut`, derived as the state precedence of [§6.4](#64-compile-job-lifecycle-on-aks-proposal) defines, which is authoritative.

### 8.3 Observability

**Basis:** Observed in code (as-is); Proposal (target).

**As-is.** `PerfWatch` phases are named `Total` [src/bflat/Program.cs:L44], `Create IL compilation` [src/bflat/BuildCommand.cs:L224], `GetEntryPoint` [src/bflat/BuildCommand.cs:L240], `C# compiler emit` [src/bflat/BuildCommand.cs:L255], `Scanner` [src/bflat/BuildCommand.cs:L657], `Native compile` [src/bflat/BuildCommand.cs:L766], `Link` [src/bflat/BuildCommand.cs:L1036] and `Objcopy` [src/bflat/BuildCommand.cs:L1058]; each prints `<name>: <elapsed>` on stdout when timing is enabled [src/bflat/PerfWatch.cs:L41-47]. `--verbose` turns on the compiler's verbose logger messages [src/bflat/BuildCommand.cs:L217-219], and `-x` prints each child-process command line before it runs [src/bflat/BuildCommand.cs:L55], [src/bflat/BuildCommand.cs:L1024-1029]. Compiler diagnostics go to stderr [src/bflat/BuildCommand.cs:L265-268] and the release-build error report goes to stderr [src/bflat/Program.cs:L94-98], while timing lines go to stdout [src/bflat/PerfWatch.cs:L45].

**Target.** Proposal: the Job, not the caller, sets `BFLAT_TIMINGS=1` (the request's literal). Proposal: container logs reach Azure Monitor and Log Analytics through the cluster's node agent, and the phase lines are parsed into duration metrics. Proposal: health is reported on three separate signals, namely the bflat exit code from the main container, the Job terminal reason, and log-based alerts. Proposal: design-level alert rules cover failed Jobs, `TimedOut` Jobs and mirror checksum mismatches, with thresholds "to be defined".

### 8.4 Determinism

**Basis:** Observed in code; Proposal (fixed Job work path).

`--deterministic` adds `/Brepro` to PE and EFI links [src/bflat/BuildCommand.cs:L824-825]. The `build` path always uses a deterministic Roslyn compilation [src/bflat/ILBuildCommand.cs:L162]. ZeroLib is built with `--deterministic` [src/bflat/bflat.csproj:L234-248]. `debloat` relies on this, because it merges assemblies only when their bytes match after normalisation [src/debloat/Program.cs:L54-64]. Absolute source paths are embedded in the debug information by default, which limits reproducibility across directories ([TS-20](#ts-20)) [src/bflat/ILBuildCommand.cs:L206-209], [src/bflat/BuildCommand.cs:L250-252]. Proposal: every Job uses the same fixed work-directory path.

### 8.5 Configuration

**Basis:** Observed in code; Proposal (target environment rule).

Settings are named with their kind and declaring or reading location, never with a value.

| Setting | Kind | Declared or read at |
| --- | --- | --- |
| `BFLAT_HOME` | Environment variable | [src/bflat/CommonOptions.cs:L89] |
| `BFLAT_LIB` | Environment variable | [src/bflat/BuildCommand.cs:L355-395] |
| `BFLAT_LD` | Environment variable | [src/bflat/BuildCommand.cs:L806-812] |
| `BFLAT_OBJCOPY` | Environment variable | [src/bflat/BuildCommand.cs:L1051-1056] |
| `BFLAT_TIMINGS` | Environment variable | [src/bflat/PerfWatch.cs:L25] |
| `OutputType`, `TargetFramework`, `AllowUnsafeBlocks`, `Version`, `SatelliteResourceLanguages` | MSBuild properties (declared) | [src/bflat/bflat.csproj:L4-10] |
| `RuntimeVersion`, `RuntimeUri`, `BlobsVersion`, `BlobsUri`, `MicrosoftCodeAnalysisCSharpVersion` | MSBuild properties (declared) | [src/bflat/bflat.csproj:L12-20] |
| `CompilerHost`, `DownloadCachePath` | MSBuild properties (declared) | [src/bflat/bflat.csproj:L39-43] |
| `LayoutOutputPath`, `IntermediateLayoutOutputPath`, `BflatName` | MSBuild properties (declared inside `BuildLayouts`) | [src/bflat/bflat.csproj:L192-197] |
| `BuildDependsOn` | SDK property (appended) | [src/bflat/bflat.csproj:L254-256] |
| `OutputPath`, `IntermediateOutputPath` | SDK properties (overridden per host) | [src/bflat/bflat.csproj:L201-207] |
| `LayoutsDirectory` | MSBuild property (declared, shared by all projects) | [src/Directory.Build.props:L3] |
| `SupportedHost`, `SupportedTarget`, `RuntimeArtifact`, `CompilerBlob`, `SdkBlob`, `Blob`, `BflatArg` | MSBuild items (not properties) | [src/bflat/bflat.csproj:L45-96], [src/bflat/bflat.csproj:L209-218] |
| `secrets.GITHUB_TOKEN`, `inputs.version`, `matrix.vm` | Workflow keys | [.github/workflows/cicd.yml:L8-20], [.github/workflows/cicd.yml:L33] |
| `Username`, `ClearTextPassword` | NuGet credential keys in the untracked contributor file | [BUILDING.md:L15-20] |

ZeroLib reads no environment variable; its configuration is the preprocessor symbols passed with `-d` [src/bflat/bflat.csproj:L234-249]. Proposal: `BFLAT_HOME` is fixed in the image, and callers cannot set environment variables, because the contract has no such field ([§5.5](#55-proposed-submission-api-contract-proposal)).

### 8.6 ZeroLib Fail-Fast Model

**Basis:** Observed in code; Assumption (external Win32 and C# semantics, cited to References).

ZeroLib and the UEFI target define the freestanding programs bflat produces; they are not bflat's hosting model, which is the bflat process and its layout [src/bflat/CommonOptions.cs:L89], [src/zerolib/README.md:L1-8].

ZeroLib has no exceptions, so every error path calls `Environment.FailFast`: the throw helpers, `RhpFallbackFailFast`, a negative array count, an array-store type mismatch and a failed allocation [src/zerolib/Internal/Stubs.cs:L51-159], and a failed lazy library or symbol binding [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L48-49], [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L64-65]. `FailFast` calls `RaiseFailFastException` on Windows [src/zerolib/System/Environment.Windows.cs:L30-36] and `SystemNative_Abort` on Linux [src/zerolib/System/Environment.Unix.cs:L30-36]; on UEFI it prints the message and spins forever [src/zerolib/System/Environment.Efi.cs:L26-33].

**Allocation arithmetic.** `RhpNewArray` fails fast on a negative count [src/zerolib/Internal/Stubs.cs:L89-90], then computes the size as `(uint)(pMT->_uBaseSize + numElements * pMT->_usComponentSize)` [src/zerolib/Internal/Stubs.cs:L92], where `_uBaseSize` is `uint` and `_usComponentSize` is `ushort` [src/zerolib/Internal/Stubs.cs:L37], [src/zerolib/Internal/Stubs.cs:L39]. Under the C# numeric-promotion rules in an unchecked context [8], the product `numElements * _usComponentSize` is computed as `int` and can wrap, the `uint` plus `int` addition is computed as `long`, and the cast to `uint` keeps the low 32 bits. The allocated size is therefore the intended size, `_uBaseSize` plus `numElements` times `_usComponentSize`, reduced modulo 2^32: exact whenever the intended size fits in 32 bits, even if the `int` product wrapped, and smaller than intended when it does not, while the header still records the original `numElements` [src/zerolib/Internal/Stubs.cs:L94] ([TS-15](#ts-15)). Later element writes can then run past the block.

**Allocation sources.** `AllocObject` fails fast on a null result [src/zerolib/Internal/Stubs.cs:L155-156]. On Windows it calls `LocalAlloc(0x40, …)` [src/zerolib/Internal/Stubs.cs:L139-142], where flag `0x40` requests zero-initialised memory according to the Win32 documentation [11], an external source. On Linux it calls `SystemNative_Malloc` [src/zerolib/Internal/Stubs.cs:L143-146], and on UEFI `AllocatePool(2, …)` [src/zerolib/Internal/Stubs.cs:L147-150]. Neither the Linux nor the UEFI call requests zeroing, so the code gives no zero-initialisation guarantee there ([TS-16](#ts-16)); that does not prove that the memory is nonzero. Nothing is ever freed: "We don't have a GC. This is all memory leaks." [src/zerolib/README.md:L6].

## 9. Architecture Decisions

**Basis:** Observed in code and reconstructed decisions (ADR-001 to ADR-009); Proposal (ADR-010 to ADR-024); Assumption (reconstructed alternatives and stack choices).

ADR-001 to ADR-009 are reconstructed from the code and the project documentation; the repository holds no ADR file [`git ls-tree -r --name-only 5c2a614`: no ADR or decision file]. ADR-010 to ADR-024 are Proposal: their decisions and alternatives are the request's technology stack assumptions, quoted verbatim (request: Technology stack assumptions), and every version or limit the request does not give reads "to be defined".

| ADR | Decision | Considered alternatives | Consequence |
| --- | --- | --- | --- |
| <a id="adr-001"></a>**ADR-001** Fused compiler | Reconstructed decision (technical specification §5.3.7); no ADR file in the repository. bflat's stated aim is a C# toolchain without dotnet, MSBuild or NuGet [README.md:L44-46]; it runs Roslyn and ILCompiler in one process with an in-memory IL hand-off [src/bflat/BuildCommand.cs:L254-257], [src/bflat/BflatTypeSystemContext.cs:L29-46] | Assumption: reconstructed from the decision's context; not recorded in the repository — official NativeAOT publish through the SDK, MSBuild and NuGet (reason: the decision record has no alternatives field) | One tool and one command; the Roslyn and runtime versions are bound together and reported by `--info` [src/bflat/bflat.csproj:L22-31], [src/bflat/Program.cs:L57-73] |
| <a id="adr-002"></a>**ADR-002** Bundled cross-toolchain | Reconstructed decision (technical specification §5.3.7); no ADR file in the repository. Each layout ships `lld`, `llvm-objcopy`, CRT objects and import libraries [src/bflat/bflat.csproj:L85-96], [src/bflat/bflat.csproj:L134-172] | Assumption: reconstructed from the decision's context; not recorded in the repository — each target platform's own SDK and linker (reason: the decision record has no alternatives field) | A supported host, Windows or Linux on x64 or arm64 [src/bflat/BuildCommand.cs:L170-182], builds any layout-backed target: the six library targets [src/bflat/bflat.csproj:L64-83] and UEFI x64 and arm64 [src/bflat/bflat.csproj:L227-230]. Per-target constraints apply; for example `--libc` selects a Linux library directory [src/bflat/BuildCommand.cs:L384-388]. Layouts are large, so `debloat` deduplicates them [.github/workflows/cicd.yml:L40-45], and the link lines are maintained in C# [src/bflat/BuildCommand.cs:L815-1020] |
| <a id="adr-003"></a>**ADR-003** Self-hosting | Reconstructed decision (technical specification §5.3.7); no ADR file in the repository. `BuildLayouts` compiles bflat with the SDK-built bflat for four hosts [src/bflat/bflat.csproj:L185-225] | Assumption: reconstructed from the decision's context; not recorded in the repository — ship bflat as an SDK-hosted .NET application (reason: the decision record has no alternatives field) | Releases are native, and the SDK is a bootstrap-only dependency [BUILDING.md:L3]. Every layout build compiles bflat's own sources [src/bflat/bflat.csproj:L209-225], which the specification records as making the compiler its own largest test input (technical specification §5.3.7) |
| <a id="adr-004"></a>**ADR-004** ZeroLib | Reconstructed decision (technical specification §5.3.7); no ADR file in the repository. A hand-written core library with no GC, no exceptions and no API outside .NET [src/zerolib/README.md:L5-6] | Assumption: reconstructed from the decision's context; not recorded in the repository — the full DotNet library only, with no UEFI target (reason: the decision record has no alternatives field) | 10–50 kB binaries [samples/Snake/README.md:L19] and UEFI support [src/bflat/BuildCommand.cs:L839-842]; memory is never freed [src/zerolib/README.md:L6]; errors call `FailFast` [src/zerolib/Internal/Stubs.cs:L51-53] |
| <a id="adr-005"></a>**ADR-005** Size-first defaults | Reconstructed decision (technical specification §5.3.7); no ADR file in the repository. Default binaries are 1–2 MB [README.md:L62], so bflat fixes feature switches and offers opt-out flags [src/bflat/BuildCommand.cs:L510-564] | Assumption: reconstructed from the decision's context; not recorded in the repository — .NET default feature-switch values (reason: the decision record has no alternatives field) | Smaller binaries and less attack surface; re-enabling a feature requires `--feature` [src/bflat/BuildCommand.cs:L555-564] |
| <a id="adr-006"></a>**ADR-006** Runtime fork via GitHub | Reconstructed decision (technical specification §5.3.7); no ADR file in the repository. Runtime changes cannot be upstreamed [README.md:L50], so BFlat.Compiler is published to GitHub Packages [src/bflat/bflat.csproj:L34], [BUILDING.md:L5] and the artifacts to GitHub Releases [src/bflat/bflat.csproj:L14], [src/bflat/bflat.csproj:L17] | Assumption: reconstructed from the decision's context; not recorded in the repository — an anonymous public feed such as nuget.org (reason: the decision record has no alternatives field) | Contributors need a PAT [BUILDING.md:L5]; the maintainer calls the choice "a mistake" [BUILDING.md:L24] |
| <a id="adr-007"></a>**ADR-007** Layout as integration contract | Reconstructed decision (technical specification §5.3.7); no ADR file in the repository. No `ProjectReference` between projects [src/bflat.Tests/bflat.Tests.csproj:L1-20]; `LayoutsDirectory` shared through [src/Directory.Build.props:L3] | Assumption: reconstructed from the decision's context; not recorded in the repository — `ProjectReference` between projects (reason: the decision record has no alternatives field) | Loose coupling; the harness finds the compiler by walking up to `layouts/` [src/bflat.Tests/BflatCompilation.cs:L65-86]; build order is enforced by the CI step order [.github/workflows/cicd.yml:L34-45], [.github/workflows/cicd.yml:L116-118] |
| <a id="adr-008"></a>**ADR-008** Stateless CLI | Reconstructed decision (technical specification §5.3.7); no ADR file in the repository. Inputs default to the `.cs` files under the current directory [src/bflat/CommonOptions.cs:L91-97], with overrides through flags and `BFLAT_` variables ([§8.5](#85-configuration)) | Assumption: reconstructed from the decision's context; not recorded in the repository — project files with an incremental build cache (reason: the decision record has no alternatives field) | Nothing to cache or migrate; every run is a full build [src/bflat/BuildCommand.cs:L146-1069] |
| <a id="adr-009"></a>**ADR-009** Prerelease CLI library | Reconstructed decision (technical specification §5.3.7); no ADR file in the repository. The System.CommandLine 2.0.0-beta4.22272.1 builder API [src/bflat/bflat.csproj:L36], [src/bflat/Program.cs:L81-85] | Assumption: reconstructed from the decision's context; not recorded in the repository — the stable System.CommandLine API (reason: the decision record has no alternatives field) | Assumption: moving to the stable package requires rewriting the CLI declarations (reason: the technical specification §5.3.7 records it, and the stable package's API is external to the repository) |
| <a id="adr-010"></a>**ADR-010** Orchestration | Proposal: AKS with Linux node pools on x64 and arm64 | Azure Container Apps jobs (request: Technology stack assumptions) | Reason (request: Technology stack assumptions): "Matches NYPA's stated direction and the Linux layouts that run on ubuntu-latest today." Proposal: NYPA operates the cluster; Windows and UEFI targets are cross-compiled only ([R-29](#r-29)); AKS version "to be defined" |
| <a id="adr-011"></a>**ADR-011** Compile execution | Proposal: One Kubernetes Job per request, activeDeadlineSeconds set | Long-running worker pool (request: Technology stack assumptions) | Reason (request: Technology stack assumptions): "One compile per process, because BuildCommand.cs holds process-wide static flags." Proposal: one intended bflat invocation per Pod attempt, with no retry (`backoffLimit` 0, restart policy `Never`); this is not an exactly-once guarantee ([R-32](#r-32)); the Job-wide deadline is "to be defined", and pod start cost per compile is unmeasured ([R-18](#r-18)) |
| <a id="adr-012"></a>**ADR-012** Node OS and image base | Proposal: Ubuntu node pool; Microsoft .NET 10 Linux runtime-deps base image plus the linux-glibc layout | Azure Linux node pool (request: Technology stack assumptions) | Reason (request: Technology stack assumptions): "glibc matches the linux-glibc layouts; the compiler is a NativeAOT-style native executable, so no full SDK is needed (assumption to verify)." Proposal: the image holds the layout and sets `BFLAT_HOME`, and bflat runs through its real path, with no symlink ([R-27](#r-27)). Assumption: the runtime-deps base is sufficient (reason: not verified, because nothing was built). Base image version "to be defined" |
| <a id="adr-013"></a>**ADR-013** Submission service | Proposal: ASP.NET Core minimal API on .NET 10, creating Jobs through the Kubernetes .NET client | Azure Functions (request: Technology stack assumptions) | Reason (request: Technology stack assumptions): "Satisfies the .NET stack requirement with the smallest component." Proposal: Kubernetes access goes through a namespace-scoped Role ([§7.3](#73-placement-and-exposure)) |
| <a id="adr-014"></a>**ADR-014** Gateway | Proposal: Azure API Management, internal virtual network mode | Application Gateway with WAF; NGINX ingress (request: Technology stack assumptions) | Reason (request: Technology stack assumptions): "Supplies JWT validation, rate limiting and routing as policies." Proposal: JWT validation, rate limiting, routing and gateway-generated error bodies are policies ([§6.4](#64-compile-job-lifecycle-on-aks-proposal)); the rate limit is "to be defined" |
| <a id="adr-015"></a>**ADR-015** Caller identity | Proposal: Microsoft Entra ID, OAuth 2.0 bearer tokens | Self-managed OIDC provider (request: Technology stack assumptions) | Reason (request: Technology stack assumptions): "Native to the Azure stack." Proposal: the roles `compile.submit` and `compile.read` are assumptions for NYPA to confirm; they authorise actions, and ownership is checked separately ([§6.4](#64-compile-job-lifecycle-on-aks-proposal)) |
| <a id="adr-016"></a>**ADR-016** Workload identity and secrets | Proposal: AKS workload identity and Azure Key Vault with the CSI secrets driver | Kubernetes Secrets (request: Technology stack assumptions) | Reason (request: Technology stack assumptions): "Removes clear-text credentials." Proposal: removes clear-text credentials at rest ([TS-25](#ts-25)) for Azure-side access and for the stored GitHub credential; it does not remove the mirror job's GitHub authentication requirement, and the credential's supply to NuGet is open ([R-39](#r-39), [§6.5](#65-cd-release-flow-proposal)) |
| <a id="adr-017"></a>**ADR-017** Storage | Proposal: Azure Blob Storage with private endpoints | Azure Files (request: Technology stack assumptions) | Reason (request: Technology stack assumptions): "Inputs and outputs are files of unknown size." Proposal: per-caller container or path scope with separate read and write identities ([§6.4](#64-compile-job-lifecycle-on-aks-proposal)); granularity and retention "to be defined" ([R-36](#r-36), [R-37](#r-37)) |
| <a id="adr-018"></a>**ADR-018** Registry and mirror | Proposal: Azure Container Registry, Premium tier | Docker Hub or GitHub Container Registry (request: Technology stack assumptions) | Reason (request: Technology stack assumptions): "Private link requires the Premium tier." Proposal: ACR holds layout images only, and the approved mirror lives in Blob Storage; hand-off, first-promotion trust and verification are as in [§6.5](#65-cd-release-flow-proposal) ([R-28](#r-28)) |
| <a id="adr-019"></a>**ADR-019** Network | Proposal: Azure CNI with network policies; Azure Firewall with an FQDN allowlist for egress | NAT gateway with network security groups (request: Technology stack assumptions) | Reason (request: Technology stack assumptions): "Implements zones Z1 to Z4 and the outbound allowlist." Proposal: implements Z1 to Z4, the internal-only ingress and the outbound allowlist; host names are to be verified ([R-40](#r-40)) |
| <a id="adr-020"></a>**ADR-020** Observability | Proposal: Azure Monitor container insights and Log Analytics | Self-hosted Prometheus and Grafana (request: Technology stack assumptions) | Reason (request: Technology stack assumptions): "Native to AKS; no agent code in bflat." Proposal: no agent code in bflat; phase lines are parsed from stdout, and exit codes, Job reasons and alerts are kept separate ([§8.3](#83-observability)) |
| <a id="adr-021"></a>**ADR-021** Scaling | Proposal: AKS cluster autoscaler; maximum concurrent Jobs "to be defined" | KEDA with a Service Bus queue (request: Technology stack assumptions) | Reason (request: Technology stack assumptions): "Jobs are short, independent and CPU-bound." Assumption: Jobs are short, independent and CPU-bound (reason: no measurement validates it, [R-17](#r-17), [R-18](#r-18)). Proposal: maximum concurrent Jobs "to be defined"; admitted work beyond capacity waits as `Queued` ([R-32](#r-32)) |
| <a id="adr-022"></a>**ADR-022** Infrastructure as code | Proposal: Bicep | Terraform (request: Technology stack assumptions) | Reason (request: Technology stack assumptions): "Azure-native and covers Azure Government." Proposal: Azure-native; its applicability to Azure Government is the request's statement, not validated here ("to be verified with NYPA"); none is written in this run |
| <a id="adr-023"></a>**ADR-023** CI/CD | Proposal: GitHub Actions with self-hosted runners on AKS | Azure DevOps Pipelines (request: Technology stack assumptions) | Reason (request: Technology stack assumptions): "The repository already uses GitHub Actions (cicd.yml)." Proposal: keeps the existing GitHub Actions investment; runner connectivity per [R-40](#r-40); none is written in this run |
| <a id="adr-024"></a>**ADR-024** Azure Government split | Proposal: Placement of each service "to be verified with NYPA" | None (request: Technology stack assumptions) | Reason (request: Technology stack assumptions): "Availability is not established by any source available to this run." Proposal: every placement "to be verified with NYPA" ([§7.4](#74-azure-government-placement-proposal)) |

## 10. Quality Requirements

Measures come only from the repository, at their citations, or read "to be defined"; QS-07 to QS-14 are Proposal scenarios for the unbuilt target.

| ID | Stimulus | System response | Measure |
| --- | --- | --- | --- |
| QS-01 | The harness compiles a hello program | Binary produced | ≤ 30,000 ms, else the process tree is killed [src/bflat.Tests/BflatCompilation.cs:L48-52] |
| QS-02 | The harness runs the binary | Expected stdout, exit code 0 | ≤ 30,000 ms [src/bflat.Tests/BflatCompilationResult.cs:L18-22] |
| QS-03 | Default build of a simple program | Native executable | 1–2 MB [README.md:L62] |
| QS-04 | Build with the four size flags | Smaller executable | Under 1 MB; 708 kB example on Windows; about 300 kB with UPX [README.md:L107] |
| QS-05 | `--stdlib:zero` build of the Snake sample | Self-contained executable | 10–50 kB [samples/Snake/README.md:L19] |
| QS-06 | `lld` fails | bflat returns `lld`'s code; deletion of the intermediates is attempted, with failures ignored | Exit code identical to `lld`'s [src/bflat/BuildCommand.cs:L1036-1042], [src/bflat/BuildCommand.cs:L1068] |
| QS-07 | Proposal: a tool hangs inside a Job | Job terminated; state `TimedOut`; no `exitCode` | `activeDeadlineSeconds` "to be defined" |
| QS-08 | Proposal: a caller exceeds its rate limit | API Management rejects with 429, `Retry-After` and the contract error body | Rate limit "to be defined" |
| QS-09 | Proposal: admitted requests exceed cluster capacity | Jobs are created and wait as `Queued` until scheduled | Maximum concurrent Jobs and queue wait "to be defined" |
| QS-10 | Proposal: the cluster cannot create the Job | The submission service returns 503 with the contract error body | "to be defined" |
| QS-11 | Proposal: compile of a representative program | Job completes | Memory per compile "to be defined"; Job duration "to be defined" |
| QS-12 | Proposal: an upstream ZIP or package mismatches its recorded checksum | Promotion stops; no layout built; alert raised | "to be defined" |
| QS-13 | Proposal: a request without a valid token or role, or for another caller's Job | 401, 403 or 404 per the contract | Latency "to be defined" |
| QS-14 | Proposal: sources larger than the limit | 413 | Size limit "to be defined" |

## 11. Risks and Technical Debt

The rows below come from the six defects the module documentation names, the gap inventory of the technical specification Sections 2.4.3, 6.1.4.3, 6.4.5.8 and 6.3.4.7, this documentation run's own observations, every unbuilt Proposal element, the unmeasured quantities and the open items.

| Debt / risk | Justification | Countermeasure |
| --- | --- | --- |
| <a id="ts-1"></a>**TS-1** Exit codes of `llvm-objcopy` passes 2 and 3 discarded | Pass 1 assigns `exitCode`, but the results of passes 2 and 3 are discarded, so the following checks test a stale value and a failed strip or debuglink still returns 0 [src/bflat/BuildCommand.cs:L1059-1064]. Source: technical specification §2.4.3, §6.1.4.3, §6.3.4.7 | Open item: code change outside this documentation run |
| <a id="ts-2"></a>**TS-2** No child-process timeouts | `lld`, `llvm-objcopy` and the launcher re-exec are started and awaited with `WaitForExit()` and no timeout [src/bflat/BuildCommand.cs:L1031-1032], [src/bflat/Program.cs:L38-39]. Source: technical specification §6.1.4.3, §6.3.4.7 | Proposal: the Job deadline bounds the whole Job; a code-level timeout is an open item outside this run |
| <a id="ts-3"></a>**TS-3** `--feature Name=False` enables the feature | Any value other than lowercase `false` means true [src/bflat/BuildCommand.cs:L562]. Source: technical specification §6.4.5.8 | Open item: code change outside this documentation run. Proposal: the API mitigates it by excluding `--feature` through the option allowlist and shape rules |
| <a id="ts-4"></a>**TS-4** `--libc` is not validated | The value becomes a path component on Linux and is compared only with `none` on Windows [src/bflat/BuildCommand.cs:L352], [src/bflat/BuildCommand.cs:L386], [src/bflat/BuildCommand.cs:L887]. Source: technical specification §2.4.3 | Open item: code change outside this documentation run. Proposal: the API mitigates it with 400 on unsupported combinations |
| <a id="ts-5"></a>**TS-5** Outer `BuildLayouts` semaphore never created | The semaphore is declared as the target's output, but the target body has no `Touch` of it, so MSBuild never skips the target as up to date on that output; its unconditional self-compile and ZeroLib steps run whenever the target runs, while steps with their own conditions or semaphores can still be skipped [src/bflat/bflat.csproj:L185-188], [src/bflat/bflat.csproj:L189-249]. Source: technical specification §2.4.3 | Open item: code change outside this documentation run |
| <a id="ts-6"></a>**TS-6** Documented versus actual behaviour | (a) README.md says `DEBUG` is "defined when not optimizing" [README.md:L113], but bflat never adds `DEBUG` automatically; it adds only `BFLAT` and the architecture and OS symbols [src/bflat/ILBuildCommand.cs:L142-157], [src/bflat/ILBuildCommand.cs:L184-187], and a user can still define it with `-d` [src/bflat/CommonOptions.cs:L52-54]. (b) samples/DynamicLibrary/README.md says `library.so` [samples/DynamicLibrary/README.md:L11]; when `-o` is omitted, the default Linux shared-library name is `liblibrary.so` [src/bflat/BuildCommand.cs:L274-298]. Source: technical specification §2.4.3 | Correct README.md and samples/DynamicLibrary/README.md in a later run; out of scope here |
| <a id="ts-7"></a>**TS-7** Architecture symbols under-documented | The README lists only `X64`/`ARM64` [README.md:L113]; the code also defines `X86` and `ARM` [src/bflat/ILBuildCommand.cs:L144-150]. Source: technical specification §2.4.3 | Correct README.md in a later run; out of scope here |
| <a id="ts-8"></a>**TS-8** Unmapped host architecture | A host architecture other than x64 or arm64 has no switch arm, and warning CS8509 is suppressed [src/bflat/BuildCommand.cs:L17], [src/bflat/BuildCommand.cs:L178-182]. Source: technical specification §2.4.3 | Open item: code change outside this documentation run |
| <a id="ts-9"></a>**TS-9** Malformed `--feature` entries dropped | Entries without a name or value are skipped silently [src/bflat/BuildCommand.cs:L557-559]. Source: technical specification §2.4.3 | Open item: code change outside this documentation run |
| <a id="ts-10"></a>**TS-10** `build-il --verbose` ignored | `build-il` declares `--verbose` [src/bflat/ILBuildCommand.cs:L49] but its handler never reads it [src/bflat/ILBuildCommand.cs:L62-129]. Source: technical specification §2.4.3 | Open item: code change outside this documentation run |
| <a id="ts-11"></a>**TS-11** `WindowsAPIs.txt` source unknown | For Windows targets the compiler reads `WindowsAPIs.txt` from the layout root [src/bflat/BuildCommand.cs:L490-492]; the file is not in the repository, and no source available to this run identifies which of the extracted archives [src/bflat/bflat.csproj:L123-183] supplies it [`git grep -n WindowsAPIs 5c2a614`: only src/bflat/BuildCommand.cs line 492]. Source: technical specification §2.4.3 | Confirm that the layout supplies `WindowsAPIs.txt` |
| <a id="ts-12"></a>**TS-12** Ubuntu-only CI | CI tests only the Ubuntu host, on one runner OS, with `windows-latest` commented out [.github/workflows/cicd.yml:L18-19], [.github/workflows/cicd.yml:L116-118]. Source: technical specification §2.4.3, §6.1.4.3 | Proposal: the CD design on AKS runners, with pinned tools |
| <a id="ts-13"></a>**TS-13** Trust on existence and no verification step | The download cache is trusted on existence [src/bflat/bflat.csproj:L101-121], and the repository has no checksum or signature step, either when consuming upstream ZIPs or when publishing release assets [.github/workflows/cicd.yml:L137-219], [`git grep -n -i -E "sha256\|sha512\|checksum" 5c2a614`: no match], [`git grep -n -i -E "signature\|gpg\|cosign" 5c2a614 -- src/bflat/bflat.csproj .github/workflows/cicd.yml`: no match]. Whether upstream or GitHub provides digests or signatures is not established by this run. Source: technical specification §6.1.4.3, §6.4.5.8, §6.3.4.7 | Proposal: the mirror with checksums ([§6.5](#65-cd-release-flow-proposal)) |
| <a id="ts-14"></a>**TS-14** Tag pushed before the release | The CD tag is pushed before the release is created, with no rollback [.github/workflows/cicd.yml:L120-135]. Source: technical specification §6.1.4.3, §6.3.4.7 | CD design and workflow hardening outside this run |
| <a id="ts-15"></a>**TS-15** ZeroLib array size reduced modulo 2^32 | The size calculation can undersize the block while the header keeps the original count ([§8.6](#86-zerolib-fail-fast-model)) [src/zerolib/Internal/Stubs.cs:L86-96]. Source: technical specification §6.4.5.8 | Code change outside this run, and a documented ZeroLib usage restriction |
| <a id="ts-16"></a>**TS-16** No zero-initialisation guarantee on Linux and UEFI | Only the Windows path requests zero-initialised memory [src/zerolib/Internal/Stubs.cs:L137-159]. Source: technical specification §6.4.5.8 | Code change outside this run, and a documented ZeroLib usage restriction |
| <a id="ts-17"></a>**TS-17** Default library search order for lazy binding | ZeroLib's lazy binding loads libraries by name with the OS default search order [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L32-68]. Source: technical specification §6.4.5.8 | Code change outside this run, and a documented ZeroLib usage restriction |
| <a id="ts-18"></a>**TS-18** No GS cookies in Zero and None builds | Non-DotNet standard libraries turn off GS cookie emission [src/bflat/BuildCommand.cs:L321-329]. Source: technical specification §6.4.5.8 | Code change outside this run, and a documented ZeroLib usage restriction |
| <a id="ts-19"></a>**TS-19** Toolchain redirection without validation | `BFLAT_HOME`, `BFLAT_LIB`, `BFLAT_LD` and `BFLAT_OBJCOPY` redirect the toolchain without validation [src/bflat/CommonOptions.cs:L89], [src/bflat/BuildCommand.cs:L355], [src/bflat/BuildCommand.cs:L806], [src/bflat/BuildCommand.cs:L1051]. Source: technical specification §6.4.5.8 | Proposal: `BFLAT_HOME` fixed in the image and no caller-set environment |
| <a id="ts-20"></a>**TS-20** Absolute build paths in debug information | Syntax trees carry absolute paths, and debug information is embedded by default [src/bflat/ILBuildCommand.cs:L206-209], [src/bflat/BuildCommand.cs:L250-252]. Source: technical specification §6.4.5.8 | Proposal: a fixed Job work path |
| <a id="ts-21"></a>**TS-21** Dispatch input interpolated into shell scripts | The `version` dispatch input is interpolated into `run:` scripts [.github/workflows/cicd.yml:L39], [.github/workflows/cicd.yml:L123-124]. Source: technical specification §6.4.5.8 | CD design and workflow hardening outside this run |
| <a id="ts-22"></a>**TS-22** Shipped compiler built without PIE | The self-compile passes `--no-pie` [src/bflat/bflat.csproj:L215]. Source: technical specification §6.4.5.8 | Accept, or rebuild with PIE outside this run |
| <a id="ts-23"></a>**TS-23** One source per artifact family | Each artifact family has one source, with no mirror or alternate URL [src/bflat/bflat.csproj:L13-17], [src/bflat/bflat.csproj:L34]. Source: technical specification §6.3.4.7 | Proposal: the mirror with checksums ([§6.5](#65-cd-release-flow-proposal)) |
| <a id="ts-24"></a>**TS-24** Authenticated reads of public packages | Authentication is required even for public package reads, so every contributor needs a PAT [BUILDING.md:L5], [BUILDING.md:L24]. Source: technical specification §6.3.4.7 | Proposal: Key Vault with workload identity for the one remaining credential ([R-39](#r-39)) |
| <a id="ts-25"></a>**TS-25** Clear-text credentials | The PAT is stored in clear text in `nuget.config`, and `GITHUB_TOKEN` is registered with `--store-password-in-clear-text` [BUILDING.md:L15-20], [.github/workflows/cicd.yml:L33]. Source: technical specification §6.3.4.7 | Proposal: Key Vault with workload identity |
| <a id="ts-26"></a>**TS-26** No explicit workflow permissions | The workflow sets no `permissions:` key, so the token's scope is the repository or organisation default, which is not visible in the repository and is not established by this run [`git grep -n -E "^\s*permissions" 5c2a614 -- .github/workflows/cicd.yml`: no match]. Source: technical specification §6.3.4.7 | CD design and workflow hardening outside this run |
| <a id="ts-27"></a>**TS-27** Archived release actions | The workflow uses `actions/create-release@v1` and `actions/upload-release-asset@v1` [.github/workflows/cicd.yml:L128], [.github/workflows/cicd.yml:L139]. Assumption: both actions are archived upstream (reason: an external fact about GitHub, not visible in the repository). Source: technical specification §6.3.4.7 | CD design and workflow hardening outside this run |
| <a id="ts-28"></a>**TS-28** `libsokol` bound without a Linux library | `libsokol` is direct-bound on Linux [src/bflat/BuildCommand.cs:L505], but the Linux link line adds no Sokol library [src/bflat/BuildCommand.cs:L899-1018]. Source: technical specification §6.3.4.7 | Open item: code change outside this documentation run |
| <a id="ts-29"></a>**TS-29** Unpinned `llvm` on the runner | The workflow runs `sudo apt-get install llvm` without a version [.github/workflows/cicd.yml:L50-51]. Source: technical specification §6.3.4.7 | Proposal: the CD design on AKS runners, with pinned tools |
| <a id="ts-30"></a>**TS-30** God method `BuildCommand.Handle` | `Handle` is a roughly 920-line method spanning every pipeline stage [src/bflat/BuildCommand.cs:L146-1069]. Source: observed in this documentation run | Open item: code change outside this documentation run |
| <a id="ts-31"></a>**TS-31** `Objcopy` timing incomplete on failure | The `Objcopy` timing span is not completed when pass 1 fails, so no `Objcopy` phase line is printed in that case [src/bflat/BuildCommand.cs:L1058-1065]. Source: observed in this documentation run | Open item: code change outside this documentation run |
| <a id="ts-32"></a>**TS-32** Unchecked `argc` precondition on Linux | `GetMainMethodArguments` allocates `new string[s_argc - 1]` [src/zerolib/Internal/Startup.Unix.cs:L38], so an `argc` of 0 requests a negative length. Assumption: the failure goes through `RhpNewArray`, which fails fast on a negative count [src/zerolib/Internal/Stubs.cs:L89-90] (reason: how the compiler lowers array allocation is not in the repository). Source: observed in this documentation run | Open item: code change outside this documentation run |
| <a id="r-1"></a>**R-1** AKS cluster with Linux x64 and arm64 node pools is unbuilt | Proposal only; no infrastructure as code is written | Build from Bicep in a later run after NYPA review |
| <a id="r-2"></a>**R-2** Compile Job per request is unbuilt | Proposal only | Implement with the submission service; verify the deadline behaviour |
| <a id="r-3"></a>**R-3** Layout images in ACR are unbuilt | Proposal; the layout size is taken from an earlier measurement ([R-24](#r-24)) | Build in CD; measure the image size |
| <a id="r-4"></a>**R-4** Submission service is unbuilt | The repository has no network API: "Not found in the code; confirm with NYPA" | Implement against the verbatim contract ([§5.5](#55-proposed-submission-api-contract-proposal)) |
| <a id="r-5"></a>**R-5** API Management policies are unbuilt | The rate-limit value is "to be defined" | Define with NYPA |
| <a id="r-6"></a>**R-6** Entra ID roles are assumptions | `compile.submit` and `compile.read` are assumed names (request: Proposed submission API contract) | Confirm with NYPA |
| <a id="r-7"></a>**R-7** Blob Storage scope and retention are unbuilt | Retention is "to be defined" | Define with NYPA |
| <a id="r-8"></a>**R-8** Key Vault and workload identity are unbuilt | Proposal only | Implement in infrastructure as code |
| <a id="r-9"></a>**R-9** Artifact mirror with checksums and controlled egress is unbuilt | Proposal only; the mechanism that collects the restore dependency closure is "to be defined" ([§6.5](#65-cd-release-flow-proposal)) | Implement in CD |
| <a id="r-10"></a>**R-10** Network policies, firewall allowlist, private endpoints and zones are unbuilt | Proposal only | Implement in infrastructure as code; penetration test |
| <a id="r-11"></a>**R-11** Observability pipeline and alert rules are unbuilt | Design level only; thresholds are "to be defined" | Define the thresholds with NYPA |
| <a id="r-12"></a>**R-12** Scaling limits are unset | Maximum concurrent Jobs are "to be defined" | Load test after the build |
| <a id="r-13"></a>**R-13** No infrastructure as code exists | Bicep is chosen ([ADR-022](#adr-022)), and none is written | Write in a later run |
| <a id="r-14"></a>**R-14** CD on AKS runners is unbuilt | Design only ([ADR-023](#adr-023)) | Implement in a later run |
| <a id="r-15"></a>**R-15** Azure Government placement is unknown | Every entry reads "to be verified with NYPA" ([§7.4](#74-azure-government-placement-proposal)) | Verify per service with NYPA |
| <a id="r-16"></a>**R-16** The delivery-platform block is generic | Anything more would cross the platform boundary and is not delivered | None; accepted scope exception, reported with [R-31](#r-31) |
| <a id="r-17"></a>**R-17** Memory per compile is unmeasured | No measurement exists; the technical specification records "Not measured" | Measure on representative workloads before setting Job requests and limits |
| <a id="r-18"></a>**R-18** Job duration is unmeasured | Not recorded in the repository | Measure; then set `activeDeadlineSeconds` |
| <a id="r-19"></a>**R-19** Contract parameters are unset | The rate limit, the 413 size limit, retention, the maximum number of Jobs and the option allowlist are "to be defined" | Define with NYPA |
| <a id="r-20"></a>**R-20** Derived requirements are unconfirmed | The NYPA BRD text is unavailable, so NYPA-BR-01 to NYPA-BR-12 are derived (request: Derived requirements) | Open item: confirm the derived requirements against the NYPA BRD |
| <a id="r-21"></a>**R-21** arc42 template was unavailable | The template the request refers to was not among the attachments | Assumption recorded in [chapter 1](#1-introduction-and-goals); re-check against the template when it is supplied |
| <a id="r-22"></a>**R-22** Units left uncommented | Their contract is not established by the code. `src/zerolib/Internal/Stubs.cs`, `RuntimeImportAttribute(string lib)`: the constructor stores nothing, and the single-argument form is unused, because every `RuntimeImport(` use passes two arguments, `"*"` and an entry name [src/zerolib/Internal/Startup.Efi.cs:L28], [src/zerolib/System/Math.cs:L213-241], [src/zerolib/System/String.cs:L77]. `src/zerolib/Internal/Startup.Efi.cs`, `EFI_TIME_CAPABILITIES.Resolution`, `EFI_TIME_CAPABILITIES.Accuracy` and `EFI_TIME_CAPABILITIES.SetsToZero`: no instance exists, because `GetTime` receives null for it [src/zerolib/System/Environment.Efi.cs:L43]. `src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs`, `ModuleFixupCell.CallingAssemblyType` and `ModuleFixupCell.DllImportSearchPathAndCookie`: declared after the two fields ZeroLib reads and never read [`git grep -n -E "CallingAssemblyType\|DllImportSearchPathAndCookie" 5c2a614 -- src`: declarations only, at lines 75 and 76] | Confirm the consumer's semantics upstream: ILCompiler for the fixup-cell fields and the attribute constructor, and the UEFI Specification [10] for `EFI_TIME_CAPABILITIES` |
| <a id="r-23"></a>**R-23** debloat comments are on local functions | Comments on the local functions `Merge` and `SanitizedAssemblyBytes` are not emitted as API documentation; CS1587 would appear only if documentation generation were enabled [8] | Accept |
| <a id="r-24"></a>**R-24** Size measurements are not re-measured | Assumption: a clean bootstrap downloads 211.3 MB, and the shipped `linux-glibc-x64` layout holds 1,562 files and 337.2 MB after `debloat`, 377.2 MB before (reason: these figures come from an earlier measurement of the release artifacts recorded in the technical specification §8.2.4, and the artifacts are not in the repository). The count of 21 ZIPs is code-derived [src/bflat/bflat.csproj:L85-96], [src/bflat/bflat.csproj:L201-207] and is not part of this row | Re-measure from the mirror |
| <a id="r-25"></a>**R-25** Option allowlist exposure | Options that take paths (`-o`, `-r`, `-res`, `--map`), response files (`@file`), raw linker or binding input (`--ldflags`, `-i`), switch overrides (`--feature`, [TS-3](#ts-3)), link bypass (`-c`), output-type selection (`--target`) and host-dependent code generation (`-m native`) widen caller control or defeat the binary-output contract [src/bflat/BuildCommand.cs:L46-92], [src/bflat/CommonOptions.cs:L26-74]. The shape rules of [§6.4](#64-compile-job-lifecycle-on-aks-proposal) exclude them, so shared-library output is not offered; the allowlist values are "to be defined" | Define the allowlist with NYPA, and decide whether shared-library builds are offered |
| <a id="r-26"></a>**R-26** Windows debug output has no artifact kind | Windows links add `/debug` when debug information is on, so a PDB is produced [src/bflat/BuildCommand.cs:L862-863]. The contract's kinds are `binary`, `dwo` and `diagnostics` only, and no kind is added. Import libraries do not arise, because the service sets `--target:exe` ([§6.4](#64-compile-job-lifecycle-on-aks-proposal)) | Confirm with NYPA how the PDB is handled within the fixed contract |
| <a id="r-27"></a>**R-27** Launcher symlink re-exec inside the image | The re-exec has no timeout [src/bflat/Program.cs:L32-42] | The image invokes the real path; verify at build |
| <a id="r-28"></a>**R-28** Trust of the first mirror | The repository verifies nothing ([TS-13](#ts-13)), and whether upstream publishes digests or signatures is not established by this run | A NYPA approver authorises the first promotion and records the digests under change control; later runs block on a mismatch ([§6.5](#65-cd-release-flow-proposal)) |
| <a id="r-29"></a>**R-29** Produced Windows and UEFI binaries are never executed in the cluster | There is no Windows node pool ([ADR-010](#adr-010)) | NYPA QA executes the outputs on the target platforms |
| <a id="r-30"></a>**R-30** Licensing of a hosted service built from this repository | The source is AGPL-3.0 [LICENSE]; the binary releases are MIT [README.md:L42], with the license injected in CD mode [.github/workflows/cicd.yml:L58-64]. The proposed image's provenance, source build or release binary, and the obligations that follow are not settled | Legal review by NYPA of the image provenance and the obligations |
| <a id="r-31"></a>**R-31** Part of NYPA-BR-07 is not delivered | That part would cross the platform boundary; only a generic separate block is shown ([R-16](#r-16)) | Accept as a scope exception; reported in the acceptance report |
| <a id="r-32"></a>**R-32** Job launch, admission, retry and duplicate starts | There is no Job retry, and resubmission is left to the caller. Kubernetes can occasionally start a Job's program twice [6]; each attempt has its own `emptyDir`, but two attempts could publish under one jobId. Admitted work beyond capacity waits as `Queued`, and 503 covers only failed Job creation | Define capacity, queue limits, resubmission guidance and a publication guard against duplicate attempts with NYPA |
| <a id="r-33"></a>**R-33** Stage and publish steps | Staging by an init container from the manifest's blob versions is proposed. The publication mechanism, which must run after bflat exits while bflat stays the main container's entry process, is not selected, so `Succeeded`, the artifact list and the publication-failure outcome are conditional on it ([§6.4](#64-compile-job-lifecycle-on-aks-proposal)) | Select and verify the mechanism, including its behaviour on upload failure and on a deadline during publication |
| <a id="r-34"></a>**R-34** Contract behaviour the verbatim contract does not define | `exitCode` and `startedAt` are omitted where bflat did not exit or did not start. The response to an empty source set is not defined. Whether the shared rate-limit rule applies to the GET endpoints, which list no 429, is unresolved. A signal-induced container termination code cannot always be told apart from a bflat exit code ([§6.4](#64-compile-job-lifecycle-on-aks-proposal)) | Confirm each behaviour with NYPA; the contract is not changed |
| <a id="r-35"></a>**R-35** Artifact read path versus gateway-only ingress | `blobUri` is usable only through a direct private Blob read, which NYPA-BR-04 does not provide for, so the read path is conditional | NYPA decides whether to accept the private-endpoint read path |
| <a id="r-36"></a>**R-36** Caller scope, identities and ownership | The tenant scope of accepted tokens, the granularity of the per-caller storage scope, the split between the service, stage, publish and caller identities, the withholding of the projected token from the bflat container, and the owner record are design-level only ([§6.4](#64-compile-job-lifecycle-on-aks-proposal), [§7.3](#73-placement-and-exposure)) | Define with NYPA; penetration-test the scope checks |
| <a id="r-37"></a>**R-37** Status persistence and retention | The service deletes a Job only after writing its terminal record; if the service is unavailable, the backstop `ttlSecondsAfterFinished` can delete a Job first, and its status is lost. The backstop value and the record retention are "to be defined" | Define with NYPA; alert on Jobs that near the backstop without a record |
| <a id="r-38"></a>**R-38** bflat version selection | The contract has no version field, and there is one image per bflat version; which version serves a request is "to be defined" | Define with NYPA |
| <a id="r-39"></a>**R-39** GitHub credential for mirroring remains | Workload identity covers Azure only; the non-persisted NuGet credential mechanism is "to be defined" | Define the mechanism; scope the credential to package read |
| <a id="r-40"></a>**R-40** Allowlist host names unverified | The release-download redirect hosts, the runner service endpoints, the package hosts, the Entra ID token endpoint and the Azure Monitor ingestion endpoints are not established by this run; the private DNS zones are design-level | Verify against the providers' documentation before building the firewall rules |
| <a id="r-41"></a>**R-41** Testing check 1 failed | No run-start baseline of untracked and ignored entries was recorded, so whether pre-existing entries are unchanged cannot be established, and no baseline is constructed afterwards; every tracked change lies in the allowed set (61 paths changed against `5c2a614`, 0 outside it), and the tree holds no untracked or ignored entry ([acceptance report](acceptance-report.md)) | Open item: resolve and re-run the check |
| <a id="r-42"></a>**R-42** QA check 2 failed | The review part is incomplete: the claim-by-claim reading of every as-is claim against its citation at `5c2a614` was not completed, and no exhaustive search for uncited as-is claims was made, so zero unsupported citations and zero uncited as-is claims are not established; the earlier reading of a sample of 88 line citations is not acceptance evidence. The automated part passes, with 0 invalid paths, ranges or searches ([acceptance report](acceptance-report.md)) | Open item: resolve and re-run the check |
| <a id="r-43"></a>**R-43** QA check 3 failed | Specification placement not verified: the assembled technical specification is not available to this run, so whether the target-first preface precedes its §1.2.2 and all module analysis cannot be inspected; the `index.md` side holds ([acceptance report](acceptance-report.md)) | Open item: resolve and re-run the check |
| <a id="r-44"></a>**R-44** QA check 5 failed | 44 target claims lack the label the labelling rule requires. In the mixed-basis sections [§5.2](#52-level-2) (1), [§6.4](#64-compile-job-lifecycle-on-aks-proposal) (11), [§6.5](#65-cd-release-flow-proposal) (3), [§7.2](#72-target-deployment-on-aks-proposal) (5) and [§8.2](#82-error-handling-and-exit-codes) (2) a Proposal sentence does not say "Proposal" itself; in [chapter 11](#11-risks-and-technical-debt) (16), the [glossary](#12-glossary) (3) and [index.md](index.md) (3) a target statement carries no label, or an external fact neither a citation nor an assumption with its reason. A claim-by-claim reading of every target claim, diagram labels included, found them; each is listed in the [acceptance report](acceptance-report.md) | Open item: resolve and re-run the check |
| <a id="r-45"></a>**R-45** QA check 8 failed | It is derived from testing checks 1 to 6, and testing check 1 fails ([R-41](#r-41)); testing checks 2 to 6 pass ([acceptance report](acceptance-report.md)) | Open item: resolve and re-run the check |
| <a id="r-46"></a>**R-46** Final re-run (testing check 7) failed | It passes only when every other check passes; in the confirming run, which reproduced every recorded result, testing check 1 and QA checks 2, 3, 5 and 8 fail ([R-41](#r-41) to [R-45](#r-45), [acceptance report](acceptance-report.md)) | Open item: resolve and re-run the check |

### 11.1 Retrospective

Every citation in this document was read against the repository at HEAD `5c2a614`. What was not verified: nothing was built and no test was run; the size figures were not re-measured ([R-24](#r-24)); memory per compile and Job duration are unmeasured ([R-17](#r-17), [R-18](#r-18)); and the placement of the target-first preface in the assembled technical specification lies outside this run. A review should weigh first the six named defects [TS-1](#ts-1) to [TS-6](#ts-6), then the unbuilt mirror ([R-9](#r-9)), the two unmeasured quantities ([R-17](#r-17), [R-18](#r-18)), the unconfirmed requirements ([R-20](#r-20)), the contract gaps ([R-34](#r-34)) and the artifact read path ([R-35](#r-35)).

## 12. Glossary

| Term | Definition |
| --- | --- |
| ACR | Azure Container Registry; in the target, the Premium-tier registry that holds only the layout images (Proposal, [ADR-018](#adr-018)) |
| `activeDeadlineSeconds` | Kubernetes Job field that bounds the Job's whole duration from Job start; when it expires, running Pods are terminated and the Job fails with reason `DeadlineExceeded` [6]. In the target its value is "to be defined" |
| AKS | Azure Kubernetes Service, the proposed orchestration platform with Linux x64 and arm64 node pools (Proposal, [ADR-010](#adr-010)) |
| API Management | Azure API Management in internal virtual network mode, the proposed only entry for API calls (Proposal, [ADR-014](#adr-014)) |
| Artifact mirror | The approved copy of the 21 release ZIPs and of the restore dependency closure, held in private Blob Storage with recorded SHA-256 digests (Proposal, [§6.5](#65-cd-release-flow-proposal)) |
| Assumption | Label for a premise this documentation adopts, always written with its reason |
| Azure Firewall | The proposed FQDN egress allowlist through which build agents reach the Z1 upstream services (Proposal, [ADR-019](#adr-019)) |
| Azure Monitor | The proposed collector of container logs, phase-line metrics and alerts (Proposal, [ADR-020](#adr-020)) |
| `backoffLimit` | Kubernetes Job field for the number of retries before the Job is marked failed [6]; 0 in the target, so a failed compile is not retried |
| bflat | The C# compiler that merges Roslyn and NativeAOT into one ahead-of-time cross-compiler [README.md:L19-21]; also the name of its executable [src/bflat/bflat.csproj:L195-196] |
| `BFLAT_HOME` | Environment variable naming the layout root; when unset, the root is the binary's directory [src/bflat/CommonOptions.cs:L89] |
| `BFLAT_LD` | Environment variable naming the linker executable in place of `bin/lld` [src/bflat/BuildCommand.cs:L806-812] |
| `BFLAT_LIB` | Environment variable replacing the probed library path [src/bflat/BuildCommand.cs:L355-395] |
| `BFLAT_OBJCOPY` | Environment variable naming the symbol tool in place of `bin/llvm-objcopy` [src/bflat/BuildCommand.cs:L1051-1056] |
| `BFLAT_TIMINGS` | Environment variable that enables the `PerfWatch` phase timing lines when it holds the value checked at [src/bflat/PerfWatch.cs:L25] |
| Bicep | Azure-native infrastructure-as-code language chosen for the target, in design only (Proposal, [ADR-022](#adr-022)) |
| Blob Storage | Azure object storage; in the target, private, versioned and caller-scoped (Proposal, [ADR-017](#adr-017)) |
| `build-il` | The verb that compiles C# sources to an IL assembly only [src/bflat/ILBuildCommand.cs:L40-129] |
| `BuildLayouts` | The MSBuild target that builds one layout per supported host [src/bflat/bflat.csproj:L185-250] |
| debloat | The CI-time tool that moves assemblies whose normalised bytes are identical in every eligible subdirectory up one level [src/debloat/Program.cs:L26-82] |
| Derived requirement | One of NYPA-BR-01 to NYPA-BR-12, derived from NYPA's stated future state rather than from the BRD, and labelled "derived, to be confirmed with NYPA" (request: Derived requirements) |
| `DownloadCachePath` | MSBuild property naming the directory where the versioned release ZIPs are cached [src/bflat/bflat.csproj:L42] |
| `.dwo` | The separate debug-information file that the first `llvm-objcopy` pass writes for Linux targets with `--separate-symbols` [src/bflat/BuildCommand.cs:L1059] |
| `emptyDir` | Kubernetes volume created with its Pod and deleted with it [6]; the Job's work root in the target |
| Entra ID | Microsoft Entra ID, the proposed identity provider for caller tokens and workload identity (Proposal, [ADR-015](#adr-015)) |
| Fixup cell | ZeroLib structure that caches a lazily resolved module handle or function address [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L70-86] |
| ILCompiler | The NativeAOT compiler namespace the native compilation engine uses [src/bflat/BuildCommand.cs:L34-35], restored with the BFlat.Compiler package [src/bflat/bflat.csproj:L34] |
| Init container | In the target, the stage step: a container that completes before bflat's main container starts (Proposal, [§6.4](#64-compile-job-lifecycle-on-aks-proposal)) |
| `jitinterface_<arch>` | Native library loaded from the application directory for `-m native` [src/bflat/InstructionSetHelpers.cs:L88-96] |
| Job | Kubernetes controller that runs Pods to completion [6]; one per accepted compile request in the target |
| Key Vault | Azure secret store that holds the GitHub credential in the target (Proposal, [ADR-016](#adr-016)) |
| Layout | The directory tree a bflat binary reads under its home path: `ref/`, `lib/` and `bin/` [src/bflat/CommonOptions.cs:L89-120], [src/bflat/BuildCommand.cs:L352-406], built per host under `layouts/` [src/bflat/bflat.csproj:L192-197] |
| `LayoutsDirectory` | MSBuild property that roots `layouts/` beside `src/` for all projects [src/Directory.Build.props:L3] |
| lld | The LLVM linker shipped in each layout's `bin/` and run as a child process [src/bflat/BuildCommand.cs:L806-812], [src/bflat/BuildCommand.cs:L1036-1038] |
| llvm-objcopy | The LLVM object tool used for the three-pass symbol split [src/bflat/BuildCommand.cs:L1044-1066] |
| Log Analytics | The proposed log store for container output and audit logs (Proposal, [ADR-020](#adr-020)) |
| Namespace | In the target, the Kubernetes scope that holds one group of workloads: `submission`, `compile-jobs` or `build-agents` (Proposal, [§7.2](#72-target-deployment-on-aks-proposal)) |
| NativeAOT | The .NET ahead-of-time compiler based on CoreCLR, which bflat merges with Roslyn [README.md:L19-21] |
| Not found in the code; confirm with NYPA | Exact text marking a target-state feature with no counterpart in the repository |
| Observed in code | Label for a claim that carries a citation into the repository at revision `5c2a614` |
| Pod | In the target, one compile attempt with its stage, bflat and publish steps (Proposal, [§6.4](#64-compile-job-lifecycle-on-aks-proposal)) |
| Private endpoint | In the target, the virtual-network entry through which Blob Storage, ACR and Key Vault are reached, with private DNS zones (Proposal, [§7.3](#73-placement-and-exposure)) |
| Proposal | Label for a target element that is designed but not built |
| Quarantine | In the target, the path where the mirror job places fetched upstream content until its digests are approved (Proposal, [§6.5](#65-cd-release-flow-proposal)) |
| Role | In the target, the namespace-scoped Kubernetes permission set of the submission service on `compile-jobs` (Proposal, [§7.3](#73-placement-and-exposure)) |
| Roslyn | The C# compiler [README.md:L19], used through the Microsoft.CodeAnalysis.CSharp package [src/bflat/bflat.csproj:L35] |
| `RuntimeExport`, `RuntimeImport` | ZeroLib attributes that mark a method as exported under, or imported from, a native symbol name [src/zerolib/Internal/Stubs.cs:L24-33] |
| RyuJIT | The .NET native code generator [README.md:L19], driven through `RyuJitCompilationBuilder` to write the object file [src/bflat/BuildCommand.cs:L484], [src/bflat/BuildCommand.cs:L749-768] |
| Self-hosted runner | In the target, a GitHub Actions runner on the AKS cluster in the `build-agents` namespace (Proposal, [ADR-023](#adr-023)) |
| `SettingsTunnel` | Compiler-wide static settings that `build` writes for non-DotNet standard libraries [src/bflat/BuildCommand.cs:L321-329] |
| to be defined | Exact text marking a value, version or limit that nobody has set |
| to be verified with NYPA | Exact text marking an Azure Government placement or availability that no source available to this run establishes |
| `ttlSecondsAfterFinished` | Kubernetes Job field that deletes a finished Job after a delay [6]; the target's backstop, "to be defined" |
| UEFI | The firmware environment for which bflat produces `.efi` images, only with `--stdlib:zero` [README.md:L28], with the linker entry `EfiMain` [src/bflat/BuildCommand.cs:L839-842] |
| Workload identity | In the target, the mechanism through which workloads obtain Entra ID tokens without stored secrets (Proposal, [ADR-016](#adr-016)) |
| Z1 | Trust zone of the GitHub-hosted services: GitHub Packages, the Releases of `bflattened/runtime` and `bflattened/blobs`, nuget.org (assumption) and Actions storage, trusted through TLS and pinned version tags [src/bflat/bflat.csproj:L13-17] |
| Z2 | Trust zone of the build host, a contributor machine or the `ubuntu-latest` runner, whose controller controls every layout it builds [BUILDING.md:L7-24], [.github/workflows/cicd.yml:L18] |
| Z3 | Trust zone of the compiler workstation, where the layout, environment and command line are fully trusted [src/bflat/CommonOptions.cs:L89], [src/bflat/BuildCommand.cs:L352-395] |
| Z4 | Trust zone of target execution, where produced binaries run under their hardening flags [src/bflat/BuildCommand.cs:L911], [src/bflat/BuildCommand.cs:L975-976] |
| ZeroLib | The minimal standard library selected with `--stdlib:zero`, with no GC and no exceptions [src/zerolib/README.md:L1-8], [README.md:L54] |

## References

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
