# bflat architecture documentation

[![Target architecture at a glance (Proposal)](img/context-view-target.png)](img/context-view-target.png)

Proposal (request: target architecture): approved NYPA callers obtain Microsoft Entra ID tokens and call an internal Azure API Management over HTTPS. Proposal: API Management validates the token and the role, applies a per-caller rate limit ("to be defined") and passes the validated caller identity to a thin .NET 10 submission service that only API Management can reach. Proposal: the service creates one Kubernetes Job per accepted request, whose Pod runs one intended bflat invocation; `backoffLimit` 0 with restart policy `Never` expresses that a failure is not retried, and because Kubernetes can occasionally start a Job's program twice [6] ([arc42.md References](arc42.md#references)), this is not an exactly-once guarantee ([R-32](arc42.md#r-32)). Proposal: a Job-wide `activeDeadlineSeconds` ("to be defined") bounds the whole Job, including scheduling, image pull, staging, bflat and publication [6], rather than timing the compiler process. Proposal: the kubelet pulls the layout image from Azure Container Registry (ACR). Proposal: in the Job an init container reads the source versions named in the submission manifest from Blob Storage into an `emptyDir`, the unchanged bflat runs as the main container's entry process and makes no network or Blob call, and a publish step writes the outputs to private Blob Storage (mechanism "to be defined", [R-33](arc42.md#r-33)). Proposal: the Job, not the caller, enables bflat's phase timings, which bflat prints to stdout [src/bflat/PerfWatch.cs:L41-49] ([arc42.md §8.3](arc42.md#83-observability)), and the node log agent forwards the container's stdout and stderr to Azure Monitor. Proposal: the service writes the manifest and status records to Blob Storage and deletes a Job only after its terminal status record is written. Proposal: build agents fetch the upstream packages and release ZIPs through an Azure Firewall allowlist into an approved Blob Storage mirror whose digests are under change control, hand that content to the unchanged `BuildLayouts`, then build the layout images and push them to ACR; the mirror job reads its GitHub credential from Key Vault through workload identity. Nothing of this target is built; it exists as documentation only. [Chapter 1 of arc42.md](arc42.md#1-introduction-and-goals) gives the full summary and the as-is findings that justify the proposal; [§6.4](arc42.md#64-compile-job-lifecycle-on-aks-proposal) details the Job lifecycle and [§6.5](arc42.md#65-cd-release-flow-proposal) the mirror and layout bootstrap.

As-is analysis: [Context and scope](arc42.md#3-context-and-scope), [Solution strategy](arc42.md#4-solution-strategy) and [Building block view](arc42.md#5-building-block-view).

## Chapters

[arc42.md](arc42.md) is the full arc42 document: front matter, chapters 1 to 12 and References. Its labelling convention, set out in the document basis, keeps observed fact, Proposal and assumption apart per claim: an observed claim carries a citation, a Proposal claim says "Proposal" or sits under a heading, caption or subgraph marked "(Proposal)", and an assumption states its reason. The final check of this convention is QA check 5, whose result the [acceptance report](acceptance-report.md) records.

- [1. Introduction and Goals](arc42.md#1-introduction-and-goals): the target at a glance (Proposal), the derived requirements NYPA-BR-01 to NYPA-BR-12, quality goals and stakeholders
- [2. Architecture Constraints](arc42.md#2-architecture-constraints): framework, dependency, host, bootstrap and licence constraints
- [3. Context and Scope](arc42.md#3-context-and-scope): as-is business and technical context
- [4. Solution Strategy](arc42.md#4-solution-strategy): the as-is strategy, the proposed strategy and the known smells with their responses
- [5. Building Block View](arc42.md#5-building-block-view): as-is whitebox, level 2 and interfaces; target building blocks and the proposed submission API contract (Proposal)
- [6. Runtime View](arc42.md#6-runtime-view): as-is build, layout bootstrap and link failure; compile Job lifecycle and CD release flow (Proposal)
- [7. Deployment View](arc42.md#7-deployment-view): as-is deployment; placement and exposure, as-is and proposed; target deployment on AKS and Azure Government placement (Proposal)
- [8. Cross-cutting Concepts](arc42.md#8-cross-cutting-concepts): security, error handling and exit codes, observability, determinism, configuration and the ZeroLib fail-fast model
- [9. Architecture Decisions](arc42.md#9-architecture-decisions): ADR-001 to ADR-024
- [10. Quality Requirements](arc42.md#10-quality-requirements): quality scenarios QS-01 to QS-14
- [11. Risks and Technical Debt](arc42.md#11-risks-and-technical-debt): technical debt TS-1 to TS-47, risks and open items from R-1, and the retrospective
- [12. Glossary](arc42.md#12-glossary): the terms the chapters use
- [References](arc42.md#references): the numbered sources the chapters cite

[arc42StylebFlat.md](arc42StylebFlat.md) is the condensed companion in the same arc42 format: it presents the projected future state first, keeps the chapter and section headings of arc42.md, and refers to arc42.md for the full tables, citations and decision records.

## Diagrams

Each diagram has a Mermaid source (`.mmd`) beside its rendered image (`.png`) in `img/`, and appears once in the arc42 section listed, whose caption states its basis and, for as-is diagrams, the citations behind it. In target diagrams every node, participant or subgraph is labelled "(Proposal)" itself or sits in a subgraph so labelled; elements that exist today, such as the Z1 upstream services, are labelled "existing" instead.

| Diagram | Source | Shows | Basis | arc42 section |
| --- | --- | --- | --- | --- |
| [context-view-target.png](img/context-view-target.png) | [context-view-target.mmd](img/context-view-target.mmd) | Target architecture at a glance (Proposal) | Proposal; Z1 upstream existing | [§1](arc42.md#1-introduction-and-goals) |
| [context-view-business-as-is.png](img/context-view-business-as-is.png) | [context-view-business-as-is.mmd](img/context-view-business-as-is.mmd) | As-is business context: actors, produced outputs and distribution | Observed in code | [§3.1](arc42.md#31-business-context) |
| [context-view-technical-as-is.png](img/context-view-technical-as-is.png) | [context-view-technical-as-is.mmd](img/context-view-technical-as-is.mmd) | As-is technical context: inputs, layout, child tools, build-time upstream and run-time counterparts | Observed in code; Assumption: restore also reaches nuget.org (reason: the repository tracks no `NuGet.config` [`git ls-tree -r --name-only 5c2a614`: no NuGet.config] and sets no `RestoreSources` [`git grep -n RestoreSources 5c2a614 -- src`: no match], while the documented contributor `nuget.config` and the workflow each add only the GitHub Packages feed [BUILDING.md:L7-22], [.github/workflows/cicd.yml:L30-33], so NuGet configuration outside the repository decides the other sources) | [§3.2](arc42.md#32-technical-context) |
| [building-block-view-level1-as-is.png](img/building-block-view-level1-as-is.png) | [building-block-view-level1-as-is.mmd](img/building-block-view-level1-as-is.mmd) | As-is level 1 building blocks | Observed in code | [§5.1](arc42.md#51-whitebox-overall-system) |
| [building-block-view-level1-target.png](img/building-block-view-level1-target.png) | [building-block-view-level1-target.mmd](img/building-block-view-level1-target.mmd) | Target level 1 building blocks (Proposal) | Proposal; Z1 upstream existing | [§5.1](arc42.md#51-whitebox-overall-system) |
| [building-block-view-level2-as-is.png](img/building-block-view-level2-as-is.png) | [building-block-view-level2-as-is.mmd](img/building-block-view-level2-as-is.mmd) | As-is level 2: the blocks inside the bflat compiler process | Observed in code | [§5.2](arc42.md#52-level-2) |
| [building-block-view-level2-target.png](img/building-block-view-level2-target.png) | [building-block-view-level2-target.mmd](img/building-block-view-level2-target.mmd) | Target level 2 (Proposal): inside the submission service and a compile Job pod | Proposal | [§5.2](arc42.md#52-level-2) |
| [sequence-build-as-is.png](img/sequence-build-as-is.png) | [sequence-build-as-is.mmd](img/sequence-build-as-is.mmd) | As-is sequence of `bflat build` | Observed in code | [§6.1](arc42.md#61-bflat-build) |
| [sequence-layout-bootstrap-as-is.png](img/sequence-layout-bootstrap-as-is.png) | [sequence-layout-bootstrap-as-is.mmd](img/sequence-layout-bootstrap-as-is.mmd) | As-is sequence of the layout bootstrap | Observed in code; Assumption: the packages other than BFlat.Compiler come from nuget.org (reason: the repository tracks no `NuGet.config` [`git ls-tree -r --name-only 5c2a614`: no NuGet.config] and sets no `RestoreSources` [`git grep -n RestoreSources 5c2a614 -- src`: no match], while the documented contributor `nuget.config` and the workflow each add only the GitHub Packages feed [BUILDING.md:L7-22], [.github/workflows/cicd.yml:L30-33], so NuGet configuration outside the repository decides the other sources); Assumption: `dotnet build` runs an implicit restore before it builds, and that restore runs `CollectPackageReferences` before it retrieves any package (reason: .NET SDK and NuGet target behaviour, not defined in the repository); Assumption: `Exists` over a file list is true only when every listed file exists (reason: MSBuild behaviour, not defined in the repository) | [§6.2](arc42.md#62-layout-bootstrap) |
| [sequence-link-failure-as-is.png](img/sequence-link-failure-as-is.png) | [sequence-link-failure-as-is.mmd](img/sequence-link-failure-as-is.mmd) | As-is sequence of a link failure with exit-code passthrough | Observed in code | [§6.3](arc42.md#63-link-failure-with-exit-code-passthrough) |
| [sequence-job-lifecycle-target.png](img/sequence-job-lifecycle-target.png) | [sequence-job-lifecycle-target.mmd](img/sequence-job-lifecycle-target.mmd) | Target compile Job lifecycle (Proposal) | Proposal | [§6.4](arc42.md#64-compile-job-lifecycle-on-aks-proposal) |
| [sequence-cd-release-target.png](img/sequence-cd-release-target.png) | [sequence-cd-release-target.mmd](img/sequence-cd-release-target.mmd) | Target CD release flow (Proposal) | Proposal | [§6.5](arc42.md#65-cd-release-flow-proposal) |
| [deployment-view-as-is.png](img/deployment-view-as-is.png) | [deployment-view-as-is.mmd](img/deployment-view-as-is.mmd) | As-is deployment: developer workstation and CI runner | Observed in code | [§7.1](arc42.md#71-as-is-deployment) |
| [deployment-view-target.png](img/deployment-view-target.png) | [deployment-view-target.mmd](img/deployment-view-target.mmd) | Target deployment on AKS (Proposal) | Proposal; Z1 upstream existing | [§7.2](arc42.md#72-target-deployment-on-aks-proposal) |
| [security-zones-as-is.png](img/security-zones-as-is.png) | [security-zones-as-is.mmd](img/security-zones-as-is.mmd) | As-is security zones Z1 to Z4 | Observed in code; zone model from the technical specification §6.4.1.2 | [§8.1](arc42.md#81-security) |
| [security-zones-target.png](img/security-zones-target.png) | [security-zones-target.mmd](img/security-zones-target.mmd) | Target security zones (Proposal) | Proposal; Z1 existing; Z4 unchanged | [§8.1](arc42.md#81-security) |

## Architecture decisions

[Chapter 9](arc42.md#9-architecture-decisions) records 24 decisions. ADR-001 to ADR-009 are reconstructed from the code and the project documentation (technical specification §5.3.7); the repository holds no ADR file [`git ls-tree -r --name-only 5c2a614`: no ADR or decision file]. ADR-010 to ADR-024 are Proposal: their decisions and alternatives are the request's technology stack assumptions (request: Technology stack assumptions).

| Decision | Basis |
| --- | --- |
| [ADR-001 Fused compiler](arc42.md#adr-001) | reconstructed |
| [ADR-002 Bundled cross-toolchain](arc42.md#adr-002) | reconstructed |
| [ADR-003 Self-hosting](arc42.md#adr-003) | reconstructed |
| [ADR-004 ZeroLib](arc42.md#adr-004) | reconstructed |
| [ADR-005 Size-first defaults](arc42.md#adr-005) | reconstructed |
| [ADR-006 Runtime fork via GitHub](arc42.md#adr-006) | reconstructed |
| [ADR-007 Layout as integration contract](arc42.md#adr-007) | reconstructed |
| [ADR-008 Stateless CLI](arc42.md#adr-008) | reconstructed |
| [ADR-009 Prerelease CLI library](arc42.md#adr-009) | reconstructed |
| [ADR-010 Orchestration](arc42.md#adr-010) | Proposal |
| [ADR-011 Compile execution](arc42.md#adr-011) | Proposal |
| [ADR-012 Node OS and image base](arc42.md#adr-012) | Proposal |
| [ADR-013 Submission service](arc42.md#adr-013) | Proposal |
| [ADR-014 Gateway](arc42.md#adr-014) | Proposal |
| [ADR-015 Caller identity](arc42.md#adr-015) | Proposal |
| [ADR-016 Workload identity and secrets](arc42.md#adr-016) | Proposal |
| [ADR-017 Storage](arc42.md#adr-017) | Proposal |
| [ADR-018 Registry and mirror](arc42.md#adr-018) | Proposal |
| [ADR-019 Network](arc42.md#adr-019) | Proposal |
| [ADR-020 Observability](arc42.md#adr-020) | Proposal |
| [ADR-021 Scaling](arc42.md#adr-021) | Proposal |
| [ADR-022 Infrastructure as code](arc42.md#adr-022) | Proposal |
| [ADR-023 CI/CD](arc42.md#adr-023) | Proposal |
| [ADR-024 Azure Government split](arc42.md#adr-024) | Proposal |

## Traceability

[traceability.md](traceability.md) traces each derived requirement NYPA-BR-01 to NYPA-BR-12, labelled "derived, to be confirmed with NYPA", to its status and reason, its arc42 sections, building blocks and ADRs, and its code path or proposed element; [§1.1](arc42.md#11-requirements-overview) repeats the same status-and-reason text.

## Module documentation

The module READMEs document the existing code only and link back to the arc42 chapters.

- [src/bflat/README.md](../../src/bflat/README.md): the bflat compiler, a CLI host with the `build` and `build-il` verbs and the root `--info` and `-v` options [src/bflat/Program.cs:L46-85].
- [src/debloat/README.md](../../src/debloat/README.md): `debloat`, the layout compactor that CI runs [.github/workflows/cicd.yml:L40-45]; it moves each `*.dll` whose normalised bytes are identical in every eligible subdirectory up one level and deletes the other copies [src/debloat/Program.cs:L26-82].
- [src/bflat.Tests/README.md](../../src/bflat.Tests/README.md): the end-to-end test harness, which finds a compiler under `layouts/` [src/bflat.Tests/BflatCompilation.cs:L65-86] and builds and runs a one-line program [src/bflat.Tests/UnitTest1.cs:L8-12].
- [src/zerolib/README.md](../../src/zerolib/README.md): ZeroLib, the minimal standard library whose `ref/zerolib.dll` is referenced for `--stdlib:zero` [src/bflat/CommonOptions.cs:L106-109] and which has no garbage collector [src/zerolib/README.md:L6].
- [src/zerolib/Internal/README.md](../../src/zerolib/Internal/README.md): ZeroLib's runtime contract, such as the allocation helpers exported under native symbol names [src/zerolib/Internal/Stubs.cs:L78-96] and lazy P/Invoke resolution [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L24-68].
- [src/zerolib/System/README.md](../../src/zerolib/System/README.md): ZeroLib's `System.*` API subset; source code that compiles against ZeroLib must also compile against .NET [src/zerolib/README.md:L5].

## Acceptance report

[acceptance-report.md](acceptance-report.md) records the results of the final read-only checks over the delivered documentation, testing checks 1 to 7 and QA checks 1 to 8; each failed or unrun check becomes an open item in [chapter 11](arc42.md#11-risks-and-technical-debt).

## Rendering

The diagrams were rendered with `@mermaid-js/mermaid-cli` 11.17.1, the version that `npx -y @mermaid-js/mermaid-cli@11.17.1 --version` reports, with this command once per diagram name:

```console
$ npx -y @mermaid-js/mermaid-cli@11.17.1 -i <repo>/docs/architecture/img/<name>.mmd -o <repo>/docs/architecture/img/<name>.png -b white
```

`<repo>` is the absolute path of the repository root. When running as root, add `-p <scratch>/puppeteer-config.json`, a Puppeteer configuration file that passes `--no-sandbox` to the headless browser. Rendering ran from a scratch directory outside the repository, so no `package.json`, lock file or `node_modules` is added to it. The `.mmd` file is the single source of each diagram, and a source edited after its render is rendered again.
