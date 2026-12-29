# Screenplay.CritterStack

Generate compiler-checked, reviewable [Cratis Screenplay](https://github.com/Cratis/Screenplay) candidates from authorized Marten, Wolverine, and independently composed .NET source semantics.

`Cratis.CritterStack.Screenplay` follows the same package architecture as `Cratis.Arc.Screenplay`: a host supplies Roslyn compilations, and the package analyzes framework conventions, builds one semantic application model, lowers it through the shared Screenplay generation SDK, prints canonical `.play` source, and verifies it with the Screenplay compiler.

This is an independent, optional Cratis compatibility project. It is not affiliated with or endorsed by the upstream projects or their owners. Marten, Wolverine, and Critter Stack names belong to their respective owners. Generated models require human review wherever diagnostics report loss or ambiguity. The package is not an automatic migration authority, production runtime, compatibility promise, or support commitment.

## Why

If you have an existing event-sourced Marten + Wolverine codebase, Screenplay.CritterStack generates a reviewable, compiler-verified Screenplay model from that source — an optional, independent on-ramp to the Cratis model-first stack. The events, commands, projections, and handlers your code already expresses become a [Screenplay](https://github.com/Cratis/Screenplay) model you can inspect and evolve with [Stage](https://github.com/Cratis/Stage), [Chronicle](https://github.com/Cratis/Chronicle), and [Arc](https://github.com/Cratis/Arc). Wherever source semantics cannot be represented faithfully, explicit diagnostics mark the spot for human review instead of guessing.

## Goals

The adapter recovers bounded Marten and Wolverine semantics — event stores, documents, aggregates, projections, queries, HTTP and message handlers, sagas, tenancy and event-wire configuration, and Vogen concepts — deterministically, without starting the application or connecting to PostgreSQL, and reports explicit diagnostics whenever source behavior cannot be represented faithfully. The complete goal list, including per-diagnostic evidence boundaries, lives in [`Documentation/goals.md`](Documentation/goals.md).

## Architecture

```text
Roslyn compilations
  -> Vogen concept contribution (when exact authored evidence exists)
  -> Critter Stack Marten/Wolverine contribution (when framework evidence exists)
  -> subject-aware concept usage binding
  -> Cratis.Screenplay.Generation (all contributions, once)
  -> verified .play source
```

`CritterStackScreenplayAdapter` remains a low-level Marten/Wolverine adapter and matches those framework APIs by metadata name without runtime package references. The generator facade depends on the separate Vogen adapter package; neither production package depends on the Vogen source-generator/runtime package used by analyzed applications.

## Generator composition

For the generic code-to-Screenplay adapter contract, evidence rules, fact vocabulary, source placement, and specification checklist, see the canonical [`Screenplay.Generation/WRITING_SOURCE_ADAPTERS.md`](https://github.com/Cratis/Screenplay.Generation/blob/main/WRITING_SOURCE_ADAPTERS.md) guide. The documentation [Marten and Wolverine case study](Documentation/guides/extend-source-adapter.md) explains how this repository applies those rules to focused specs, diagnostics, and public compatibility evidence.

The parameterless facade composes Vogen and Critter Stack by default. Each adapter first identifies whether it can analyze the supplied projects, then contributes independently identified facts to one `ScreenplayDefinitionGenerator`:

```csharp
var result = new CritterStackScreenplayGenerator().Generate(
    projects,
    new CritterStackScreenplayOptions { Domain = "Ordering" });
```

Hosts can replace the default composition with one collection expression. Adapter order does not choose conflicts, and each contribution retains its own adapter identity and evidence:

```csharp
IDotNetScreenplayAdapter[] adapters =
[
    new VogenConceptScreenplayAdapter(),
    new CritterStackScreenplayAdapter(),
    externalAdapter
];

var generator = new CritterStackScreenplayGenerator(adapters);
var result = generator.Generate(projects, options);
```

Use `MartenScreenplayAdapter` and `WolverineScreenplayAdapter` to analyze Marten and Wolverine independently. Either can be used alone, or both can be passed in the same roster:

```csharp
var generator = new CritterStackScreenplayGenerator(
    [new MartenScreenplayAdapter(), new WolverineScreenplayAdapter()]);
var result = generator.Generate(projects, options);
```

For Wolverine message handlers that use Marten's `[AggregateHandler]`, `[WriteAggregate]`, or `[ReadAggregate]`, and HTTP command endpoints that use them or `[Aggregate]`, add `WolverineMartenScreenplayAdapter` to the roster:

```csharp
var generator = new CritterStackScreenplayGenerator(
    [new MartenScreenplayAdapter(), new WolverineScreenplayAdapter(), new WolverineMartenScreenplayAdapter()]);
var result = generator.Generate(projects, options);
```

`WOLVERINE0033` identifies the owning adapter for these handlers and endpoints. `WOLVERINE0040` means the integration adapter found a handler or endpoint but does not emit it, because it could not prove its complete aggregate workflow. For a GET endpoint returning the same aggregate it loads with `[ReadAggregate]`, the adapter models the query and its returned read model. For proved aggregate commands that enforce consistency, `WOLVERINE0003` reports that the stream version check is not represented. Natural-key lookups are not supported. An endpoint's first returned value is normally the response body, not an event; put `[EmptyResponse]` on the method or class when it is the event. See [Independent adapters and the combined adapter](Documentation/goals.md#independent-adapters-and-the-combined-adapter) for the remaining differences.

`WolverineScreenplayAdapter` requires Screenplay.Generation 0.45.2 or later. For a Wolverine application whose handlers are discovered only by convention, select the host project with `UseWolverine` along with its handler libraries. Convention-only handlers do not establish Wolverine use by themselves.

For an explicit roster containing described adapters and no combined `CritterStackScreenplayAdapter`, the facade uses `DotNetAdapterRegistration.For` for described adapters and `ForLegacy` only for legacy participants. The shared runner rejects duplicate adapter IDs before probing or analyzing those registrations, even when their versions differ, while unrelated registrations can still run. The generated result retains the admitted snapshot in `AdapterRun`; reversing the roster does not resolve conflicts or choose a winner. Each generation run creates fresh admission state. When the composed run adds keys, it records the key facts, so its Marten descriptor can differ from `MartenScreenplayAdapter.Descriptor`.

The standalone Marten adapter keeps its existing read-model output; only the composed CritterStack generator adds proven keys that are compatible with its generated queries.

The combined adapter cannot be registered alongside an atomic Marten, Wolverine, or Wolverine–Marten adapter: the facade raises `OverlappingCritterStackAdapters` before any adapter callbacks. Hosts invoking the shared runner directly must avoid the same overlapping coverage themselves; the identities differ, so duplicate-ID rejection cannot detect it. The parameterless facade and all-legacy compatibility rosters retain their existing generation path.

The existing `(IDotNetScreenplayAdapter, ScreenplayDefinitionGenerator)` constructor remains available for hosts that supply one adapter and their own shared pipeline.

Shared generation infrastructure lives in [`Cratis/Screenplay.Generation`](https://github.com/Cratis/Screenplay.Generation). Cratis CLI owns `MSBuildWorkspace`, project/host selection, output, and the source context supplied for each selected project. The host must map its exact authored `Project.Documents` syntax trees and choose the stable project identity, display root, and case policy; adapters consume that context and do not infer source identity from physical Roslyn paths.

Project-aware generation derives placement from one fixed `DotNetSourceStructures` snapshot after Marten and Wolverine have established each artifact's semantic role. Configure an optional project-relative `FeatureRoot`, `Module`, and `NamespaceSegmentsToSkip` through `CritterStackScreenplayOptions`; folder and namespace placement must agree, and invalid, partial, ambiguous, or conflicting structures fail closed with `DOTNETSP####` diagnostics. Events shared by Marten and Wolverine use the strongest proven semantic role, while custom projections and Wolverine saga artifacts remain deliberately unplaced.

The `Generate(Compilation, ...)` facade and project calls without source context retain the legacy placement behavior. Supplying host-owned source context opts a project set into strict shared placement. This keeps existing compilation-only consumers compatible while allowing project-aware hosts to use stable shared placement and provenance.

The canonical runner uses source-path policy v1 with workspace-relative display paths and ordinal identity casing. Its stable project identity is the repository-relative project path without the `.csproj` extension, and each source identity uses the project-relative document path. This preserves the existing displayed paths while keeping physical checkout roots out of identities and policy reporting.

A compatibility-only heuristic can supply a legacy display range for a source-backed referenced-project symbol **after** Critter Stack's existing semantic discovery has admitted that symbol. It considers only declarations accepted by the shared authored-source heuristic, orders safe workspace-relative ranges deterministically, excludes generated names and headers, and never participates in artifact or fact admission. The range carries no `SourceFileIdentity`. This fallback requires a fully qualified `SourceRoot` and a declaration beneath it; otherwise `Source` is omitted rather than exposing an absolute path or basename. The strict location path never admits generated or out-of-context trees. The `Generate(Compilation, ...)` convenience overload has neither host-owned source context nor a safe source root, so its evidence omits source provenance. Hosts that need stable identity must call the project-aware overload with an explicit source context.

## Generation reports

Call `GenerateReport` on `CritterStackScreenplayGenerator` to get the generated definition and its [realization and provenance report](https://github.com/Cratis/Screenplay.Generation/blob/main/Documentation/guides/read-the-generation-report.md) from one analysis. Supply the selected projects with host-owned source context so report evidence can use stable, portable paths.

```csharp
var result = new CritterStackScreenplayGenerator().GenerateReport(
    projects,
    new CritterStackScreenplayOptions { Domain = "Ordering" });

if (result.Report is not null)
{
    File.WriteAllBytes("generation-report.json", result.CanonicalBytes.ToArray());
}
```

Use `result.Definition` for the generated `.play` source and generation diagnostics. `GenerateReport` can add warnings about omitted artifacts and relationships that `Generate` does not report. In a composed run, the first fact keeps its ID and later facts with the same ID get an ordinal suffix in the report, but only if no adapter input refers to that ID and the generated source and diagnostic details are unchanged.

A report can be available even when generation reports errors. If report emission is refused, `result.Report` is `null` and `result.Refusals` explains why; the definition is still available. Write `CanonicalBytes` directly rather than serializing `Report` again.

## Compatibility fixtures

The compatibility plan uses:

- Wolverine's current `src/Samples/IncidentService`;
- `CritterStackHelpDesk` for Marten 6/Wolverine 1 behavior;
- BankAccountES and other focused applications from the pinned public `CritterStackSamples` repository;
- MartenWithProjectAspire for instance-registered async, multi-stream, and event projections;
- the repository-owned `VogenConcepts` fixture pinned to Vogen 8.0.7, Marten 9.62.0, and Wolverine 6.64.2, including the canonical store-agnostic DCB and authored saga APIs.

## Supported conventions and versions

The [conventions and diagnostics reference](Documentation/goals.md#conventions-and-diagnostics) covers projection deletion registrations, Wolverine reference reads, returned `MartenOps` factories, and authored middleware. Proven Marten backend ownership keeps store-owned occurrences distinct, including stores with equal event-model names. The reference also describes unrepresented event forwarding, response policies, natural-key identity, and enum numbering. Failure-only messages stay in diagnostics rather than becoming success-path consequences.

[Authored persistence abstraction analysis](Documentation/goals.md#opt-in-authored-persistence-abstractions) is opt-in through `CritterStackScreenplayOptions.FollowAuthoredAbstractions`, which defaults to `false`. It requires selected authored implementations to agree; incomplete or conflicting dispatch produces `WOLVERINE0029` rather than guessed persistence. A standalone `BoundaryAggregate` marker produces `WOLVERINE0014`, not an inferred aggregate workflow.

The main dependency pins are Cratis Screenplay 7.61.1, Generation SDK 0.49.0, Marten 10.5.0, and Wolverine 7.2.0. IncidentService has separate pins: Marten.AspNetCore 9.62.0 and Wolverine HTTP integration packages 6.64.2.

These pinned samples and focused source-shape specs provide compatibility evidence for the versions and behaviors they exercise. They do not establish a broad support promise or replace the requirement for a wholly Cratis-owned deterministic release fixture.

See:

- [`Documentation/index.md`](Documentation/index.md) — documentation entry point and current boundaries
- [Stage: Build a renderer target](https://github.com/Cratis/Stage/blob/main/Documentation/guides/build-renderer-target.md) — canonical renderer-target guidance

## Build and test

The specifications use Cratis.Specifications 5.3.0 and the native xUnit v3 executable runner. `global.json` selects .NET SDK 11.0.100 with `latestFeature` roll-forward. The mixed specification suite and canonical tool target .NET 11 only; the library targets net10.0 and net11.0 in Release and remains a library. The Release build and clean package-consumer check cover the .NET 10 library surface.

```shell
dotnet build Screenplay.CritterStack.slnx --configuration Debug --warnaserror
bash .github/scripts/run-specifications.sh Debug
dotnet build Screenplay.CritterStack.slnx --configuration Release -p:Version=9999.0.0 --warnaserror
bash .github/scripts/run-specifications.sh Release
dotnet pack Screenplay.CritterStack.slnx --no-build --configuration Release -o Artifacts/NuGet -p:Version=9999.0.0
./scripts/verify-package-consumer.sh 9999.0.0 Artifacts/NuGet
```

The clean-package-consumer script reads its expected Screenplay and Generation versions from `Directory.Packages.props`. Running the consumer executable directly requires `EXPECTED_SCREENPLAY` and `EXPECTED_GENERATION`; it fails explicitly when either is missing.

For canonical golden comparisons, set `CRATIS_CANONICAL_ACTUAL_DIR` to an output directory to retain normalized `<sample>.play.txt` and `<sample>.diagnostics.txt` files before comparison. This works for matching and mismatching results and does not rewrite checked-in fixtures. With the variable unset, no actual-output files are written. The canonical CI workflow uploads `canonical-actual` on failure when files exist and retains it for seven days.

Package baseline validation remains enabled; the compatibility suppression file permits only the intentional removal of the .NET 8 and .NET 9 package targets.

The runner writes fresh logs and TRX files under `TestResults/`. Missing projects or executables, nonzero child exits, and missing, invalid, or zero-test TRX results fail the run. Run `bash .github/scripts/run-specifications.sh --self-test` to exercise these guards (Node.js required); validating TRX results requires Python 3.

Run the specification project directly (append `.exe` on Windows):

```shell
Source/DotNET/CritterStack.Specs/bin/Debug/net11.0/Cratis.CritterStack.Screenplay.Specs
```

Use `-class`, `-method`, or `-namespace` with fully qualified names to filter tests; `-?` lists all options. `dotnet test Screenplay.CritterStack.slnx --configuration Debug --no-build` and IDE test explorers remain supported through the VSTest adapter; no Microsoft.Testing.Platform configuration is required.

## The Cratis ecosystem

This project is part of [Cratis](https://www.cratis.io) — tools for building event-sourced and CQRS applications.

- **[Chronicle](https://github.com/Cratis/Chronicle)** — event-sourcing database and runtime. Orleans-based kernel, pluggable storage (MongoDB default; PostgreSQL, SQL Server, SQLite, in-memory), language-agnostic gRPC contracts. [Docs](https://www.cratis.io/chronicle/)
- **Chronicle clients** — first-class [.NET SDK](https://github.com/Cratis/Chronicle), plus [TypeScript](https://github.com/Cratis/Chronicle.TypeScript), [Kotlin/Java](https://github.com/Cratis/Chronicle.Kotlin), and [Elixir](https://github.com/Cratis/Chronicle.Elixir); [Python](https://github.com/Cratis/Chronicle.Python) coming soon. AI agents connect through the [Chronicle MCP server](https://github.com/Cratis/Chronicle.Mcp).
- **[Arc](https://github.com/Cratis/Arc)** — opinionated CQRS framework for ASP.NET Core with commands, queries, validation, authorization, and TypeScript proxy generation. Works without event sourcing. [Docs](https://www.cratis.io/arc/)
- **[Components](https://github.com/Cratis/Components)** — React components aligned with Arc patterns. [Docs](https://www.cratis.io/components/)
- **[CLI](https://github.com/Cratis/cli) + Workbench** — inspect and diagnose Chronicle from the terminal or the browser. [Docs](https://www.cratis.io/cli/)
- **Model-first layer** — [Studio](https://github.com/Cratis/Studio), [Screenplay](https://github.com/Cratis/Screenplay), [Stage](https://github.com/Cratis/Stage), [Scene](https://github.com/Cratis/Scene), [Prologue](https://github.com/Cratis/Prologue)
- **Supporting** — [Fundamentals](https://github.com/Cratis/Fundamentals), [Specifications](https://github.com/Cratis/Specifications), [Synopsis](https://github.com/Cratis/Synopsis), [Lens](https://github.com/Cratis/Lens), [Narrator](https://github.com/Cratis/Narrator), and free [AI tooling](https://github.com/Cratis/AI); [Ensemble](https://github.com/Cratis/Ensemble) coming soon
- **[Samples](https://github.com/Cratis/Samples)** — runnable event sourcing and CQRS samples for the whole stack

Licensing and access terms vary by product.

## License

Screenplay.CritterStack is licensed under the [MIT license](LICENSE).
