// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json;

namespace Cratis.CritterStack.Screenplay.for_FactParity;

/// <summary>The independent Marten and Wolverine adapters place shared events and slices where the combined adapter places them.</summary>
public class when_marten_and_wolverine_share_placements : given.a_wolverine_event_sourcing_comparison
{
    const string OneNamespace = """
        namespace FactParity.Orders
        {
            using JasperFx.Events;
            using Wolverine.Persistence.EventSourcing;

            public sealed record OrderPlaced(System.Guid OrderId);
            public sealed record OrderShipped(System.Guid OrderId);
            public sealed record Order(System.Guid Id)
            {
                public static Order Create(OrderPlaced placed) => new(placed.OrderId);
                public Order Apply(OrderShipped shipped) => this;
            }
            public sealed record PlaceOrder(System.Guid OrderId);
            public sealed record ShipOrder(System.Guid OrderId);
            public static class PlaceOrderHandler
            {
                public static void Handle(PlaceOrder command, [WriteModel] IEventStream<Order> order) => order.AppendOne(new OrderPlaced(command.OrderId));
            }
            public static class ShipOrderHandler
            {
                public static void Handle(ShipOrder command, [WriteModel] IEventStream<Order> order) => order.AppendOne(new OrderShipped(command.OrderId));
            }
            public static class OrderEndpoints
            {
                [Wolverine.Http.WolverineGet("/orders/{id}")]
                public static Order? Get(System.Guid id) => null;
            }
            public static class Registration
            {
                public static void Register(Marten.Events.Projections.ProjectionOptions projections) => projections.Snapshot<Order>();
            }
        }
        """;

    const string NamespacePerFeature = """
        namespace FactParity.Orders.Placing
        {
            using JasperFx.Events;
            using Wolverine.Persistence.EventSourcing;

            public sealed record OrderPlaced(System.Guid OrderId);
            public sealed record PlaceOrder(System.Guid OrderId);
            public static class PlaceOrderHandler
            {
                public static void Handle(PlaceOrder command, [WriteModel] IEventStream<FactParity.Orders.Viewing.Order> order) => order.AppendOne(new OrderPlaced(command.OrderId));
            }
        }
        namespace FactParity.Orders.Shipping
        {
            using JasperFx.Events;
            using Wolverine.Persistence.EventSourcing;

            public sealed record OrderShipped(System.Guid OrderId);
            public sealed record ShipOrder(System.Guid OrderId);
            public static class ShipOrderHandler
            {
                public static void Handle(ShipOrder command, [WriteModel] IEventStream<FactParity.Orders.Viewing.Order> order) => order.AppendOne(new OrderShipped(command.OrderId));
            }
        }
        namespace FactParity.Orders.Viewing
        {
            public sealed record Order(System.Guid Id)
            {
                public static Order Create(FactParity.Orders.Placing.OrderPlaced placed) => new(placed.OrderId);
                public Order Apply(FactParity.Orders.Shipping.OrderShipped shipped) => this;
            }
            public static class OrderEndpoints
            {
                [Wolverine.Http.WolverineGet("/orders/{id}")]
                public static Order? Get(System.Guid id) => null;
            }
            public static class Registration
            {
                public static void Register(Marten.Events.Projections.ProjectionOptions projections) => projections.Snapshot<Order>();
            }
        }
        """;

    const string TwoProducers = """
        namespace FactParity.Orders.Recording
        {
            public sealed record OrderPlaced(System.Guid OrderId);
        }
        namespace FactParity.Orders.Placing
        {
            using JasperFx.Events;
            using Wolverine.Persistence.EventSourcing;

            public sealed record PlaceOrder(System.Guid OrderId);
            public static class PlaceOrderHandler
            {
                public static void Handle(PlaceOrder command, [WriteModel] IEventStream<FactParity.Orders.Viewing.Order> order) => order.AppendOne(new FactParity.Orders.Recording.OrderPlaced(command.OrderId));
            }
        }
        namespace FactParity.Orders.Reordering
        {
            using JasperFx.Events;
            using Wolverine.Persistence.EventSourcing;

            public sealed record RepeatOrder(System.Guid OrderId);
            public static class RepeatOrderHandler
            {
                public static void Handle(RepeatOrder command, [WriteModel] IEventStream<FactParity.Orders.Viewing.Order> order) => order.AppendOne(new FactParity.Orders.Recording.OrderPlaced(command.OrderId));
            }
        }
        namespace FactParity.Orders.Viewing
        {
            public sealed record Order(System.Guid Id)
            {
                public static Order Create(FactParity.Orders.Recording.OrderPlaced placed) => new(placed.OrderId);
            }
            public static class Registration
            {
                public static void Register(Marten.Events.Projections.ProjectionOptions projections) => projections.Snapshot<Order>();
            }
        }
        """;

    const string ConsumedOnly = """
        namespace FactParity.Orders.Recording
        {
            public sealed record OrderImported(System.Guid OrderId);
        }
        namespace FactParity.Orders.Viewing
        {
            public sealed record Order(System.Guid Id)
            {
                public static Order Create(FactParity.Orders.Recording.OrderImported imported) => new(imported.OrderId);
            }
            public sealed record CancelOrder(System.Guid OrderId);
            public static class CancelOrderHandler
            {
                public static void Handle(CancelOrder command) { }
            }
            public static class OrderEndpoints
            {
                [Wolverine.Http.WolverineGet("/orders/{id}")]
                public static Order? Get(System.Guid id) => null;
            }
            public static class Registration
            {
                public static void Register(Marten.Events.Projections.ProjectionOptions projections) => projections.Snapshot<Order>();
            }
        }
        """;

    const string DomainProject = """
        namespace FactParity.Orders
        {
            public sealed record OrderPlaced(System.Guid OrderId);
            public sealed record Order(System.Guid Id)
            {
                public static Order Create(OrderPlaced placed) => new(placed.OrderId);
            }
            public static class Registration
            {
                public static void Register(Marten.Events.Projections.ProjectionOptions projections) => projections.Snapshot<Order>();
            }
        }
        """;

    const string ApplicationProject = """
        namespace FactParity.Ordering.Placing
        {
            using JasperFx.Events;
            using Wolverine.Persistence.EventSourcing;

            public sealed record PlaceOrder(System.Guid OrderId);
            public static class PlaceOrderHandler
            {
                public static void Handle(PlaceOrder command, [WriteModel] IEventStream<FactParity.Orders.Order> order) => order.AppendOne(new FactParity.Orders.OrderPlaced(command.OrderId));
            }
        }
        """;

    const string NamedStore = """
        namespace FactParity.Orders
        {
            using JasperFx.Events;
            using Wolverine.Persistence.EventSourcing;

            public interface IOrders : Marten.IDocumentStore;
            public sealed record OrderPlaced(System.Guid OrderId);
            public sealed record Order(System.Guid Id)
            {
                public static Order Create(OrderPlaced placed) => new(placed.OrderId);
            }
            public sealed record PlaceOrder(System.Guid OrderId);
            [Wolverine.Marten.MartenStore(typeof(IOrders))]
            public static class PlaceOrderHandler
            {
                public static void Handle(PlaceOrder command, [WriteModel] IEventStream<Order> order) => order.AppendOne(new OrderPlaced(command.OrderId));
            }
            public static class Registration
            {
                public static void Register(Microsoft.Extensions.DependencyInjection.IServiceCollection services) =>
                    Marten.MartenServiceCollectionExtensions.AddMartenStore<IOrders>(services, options => options.Projections.Snapshot<Order>());
            }
        }
        """;

    const string BesideNamedStoreReadModel = """
        namespace FactParity.Orders
        {
            public interface IOrders : Marten.IDocumentStore;
            public sealed record OrderImported(System.Guid OrderId);
            public sealed record Order(System.Guid Id)
            {
                public static Order Create(OrderImported imported) => new(imported.OrderId);
            }
            public sealed record NotifyCustomer(System.Guid OrderId);
            public sealed record CustomerNotified(System.Guid OrderId);
            public static class NotifyCustomerEndpoint
            {
                [Wolverine.Http.WolverinePost("/orders/notify")]
                public static CustomerNotified Post(NotifyCustomer command) => new(command.OrderId);
            }
            public static class Registration
            {
                public static void Register(Microsoft.Extensions.DependencyInjection.IServiceCollection services) =>
                    Marten.MartenServiceCollectionExtensions.AddMartenStore<IOrders>(services, options => options.Projections.Snapshot<Order>());
            }
        }
        """;

    const string Projections = """
        namespace Marten.Events.Projections
        {
            public sealed class ProjectionOptions { public void Snapshot<T>() { } }
        }
        """;

    static readonly string[] _rows = ["OneNamespace", "NamespacePerFeature", "TwoProducers", "ConsumedOnly", "TwoProjects", "NamedStoreReadModel"];

    readonly Dictionary<string, Results> _results = [];
    GeneratedScreenplayDefinition _martenAlone = null!;
    Results _namedStoreHandler = null!;
    GeneratedScreenplayDefinition _namedStoreMartenAlone = null!;

    public static TheoryData<string> Rows => [.. _rows];

    void Because()
    {
        var framework = $"{Framework}\n{MartenFramework}\n{PersistenceFramework}\n{EventFramework}\n{Projections}";
        foreach (var (row, application) in new[]
        {
            ("OneNamespace", OneNamespace), ("NamespacePerFeature", NamespacePerFeature), ("TwoProducers", TwoProducers), ("ConsumedOnly", ConsumedOnly)
        })
        {
            _results[row] = Generate(ProjectFor("FactParity", framework, application));
        }

        // Two projects see the framework surface as a compiled package, the way the real applications do.
        var package = Package(framework);

        // A named store needs its projections on the store options the registration configures.
        var storeFramework = framework.Replace(
            "public MartenRegistry Schema { get; } = new();",
            "public MartenRegistry Schema { get; } = new(); public Events.Projections.ProjectionOptions Projections { get; } = new();",
            StringComparison.Ordinal);
        _results["NamedStoreReadModel"] = Generate(ProjectFor("FactParity", storeFramework, BesideNamedStoreReadModel));
        _namedStoreHandler = Generate(ProjectFor("FactParity", storeFramework, NamedStore));
        _namedStoreMartenAlone = new CritterStackScreenplayGenerator([new MartenScreenplayAdapter()])
            .Generate([ProjectFor("FactParity", storeFramework, NamedStore)], Options);
        var domain = ProjectFor("FactParity.Domain", null, DomainProject, package);
        _results["TwoProjects"] = Generate(domain, ProjectFor("FactParity.Application", null, ApplicationProject, package, domain.Compilation.ToMetadataReference()));
        _martenAlone = new CritterStackScreenplayGenerator([new MartenScreenplayAdapter()])
            .Generate([ProjectFor("FactParity", framework, OneNamespace)], Options);
    }

    static CritterStackScreenplayOptions Options => new() { Domain = "FactParity" };

    [Theory]
    [MemberData(nameof(Rows))]
    void should_report_no_errors_in_either_roster_order(string row) => string.Join('\n', _results[row].Independent
        .SelectMany(_ => _.Diagnostics)
        .Where(_ => _.Severity == GenerationDiagnosticSeverity.Error)
        .Select(_ => $"{_.Code} {_.Message}")).ShouldEqual(string.Empty);

    [Theory]
    [MemberData(nameof(Rows))]
    void should_resolve_identical_graphs_in_both_roster_orders(string row) =>
        JsonSerializer.Serialize(_results[row].MartenFirst.Graph).ShouldEqual(JsonSerializer.Serialize(_results[row].WolverineFirst.Graph));

    [Theory]
    [MemberData(nameof(Rows))]
    void should_place_as_the_combined_adapter_marten_first(string row) => Placements(_results[row].MartenFirst).ShouldEqual(Placements(_results[row].Combined));

    [Theory]
    [MemberData(nameof(Rows))]
    void should_place_as_the_combined_adapter_wolverine_first(string row) => Placements(_results[row].WolverineFirst).ShouldEqual(Placements(_results[row].Combined));

    [Theory]
    [InlineData("OneNamespace", ArtifactKind.Command, "PlaceOrder", "PlaceOrder:StateChange")]
    [InlineData("OneNamespace", ArtifactKind.Event, "OrderPlaced", "PlaceOrder:StateChange")]
    [InlineData("OneNamespace", ArtifactKind.Command, "ShipOrder", "ShipOrder:StateChange")]
    [InlineData("OneNamespace", ArtifactKind.Event, "OrderShipped", "ShipOrder:StateChange")]
    [InlineData("OneNamespace", ArtifactKind.ReadModel, "Order", "Order:StateView")]
    [InlineData("OneNamespace", ArtifactKind.Reducer, "OrderSnapshot", "Order:StateView")]
    [InlineData("TwoProducers", ArtifactKind.Event, "OrderPlaced", "Recording:StateChange")]
    [InlineData("ConsumedOnly", ArtifactKind.Event, "OrderImported", "Recording:StateView")]
    [InlineData("TwoProjects", ArtifactKind.Event, "OrderPlaced", "Placing:StateChange")]
    void should_put_the_artifact_in_its_slice(string row, ArtifactKind kind, string name, string slice)
    {
        var result = _results[row].MartenFirst;
        var key = result.Graph.Artifacts.Single(_ => _.Key.Kind == kind && _.Variants.Any(variant => variant.Definition.Name == name)).Key;
        var placement = result.Graph.Placements.Single(_ => _.Artifact == key).EffectiveVariants.Single().Placement;
        $"{placement.Slice}:{placement.SliceKind}".ShouldEqual(slice);
    }

    [Theory]
    [InlineData(ArtifactKind.ReadModel)]
    [InlineData(ArtifactKind.Aggregate)]
    void should_resolve_one_order(ArtifactKind kind) =>
        _results["OneNamespace"].MartenFirst.Graph.Artifacts.Count(_ => _.Key.Kind == kind && _.Variants.Any(variant => variant.Definition.Name == "Order")).ShouldEqual(1);

    [Fact] void should_report_the_split() => _results["OneNamespace"].Independent.All(_ => _.Diagnostics.Any(diagnostic => diagnostic.Code == "GEN0079")).ShouldBeTrue();

    [Theory]
    [MemberData(nameof(Rows))]
    void should_resolve_the_same_except_for_read_model_keys_without_the_facade(string row) =>
        JsonSerializer.Serialize(_results[row].Runner.Graph).ShouldEqual(JsonSerializer.Serialize(WithoutReadModelKeys(_results[row].MartenFirst.Graph)));

    static ResolvedApplicationGraph WithoutReadModelKeys(ResolvedApplicationGraph graph) => graph with
    {
        Artifacts = [.. graph.Artifacts.Select(artifact => artifact.Key.Kind != ArtifactKind.ReadModel ? artifact : artifact with
        {
            Variants = [.. artifact.Variants.Select(variant => variant with
            {
                Definition = variant.Definition with { Properties = [.. variant.Definition.Properties.Select(property => property with { IsIdentifier = false })] },
                SupportingFacts = [.. variant.SupportingFacts.Where(fact => !fact.Value.StartsWith("marten:read-model-key:", StringComparison.Ordinal))]
            })]
        })]
    };

    [Fact] void should_not_change_the_source_of_marten_alone() => _martenAlone.Source.ShouldEqual(MartenAloneSource);
    [Fact] void should_not_change_the_diagnostics_of_marten_alone() => string.Join('\n', _martenAlone.Diagnostics.Select(_ => _.Code).Order(StringComparer.Ordinal)).ShouldEqual(MartenAloneDiagnostics);
    [Fact] void should_not_change_the_placements_of_marten_alone() => Placements(_martenAlone).ShouldEqual(MartenAlonePlacements);

    // The independent Wolverine adapter omits handlers bound to a named Marten store, so there is no combined placement to match.
    [Fact] void should_report_no_errors_for_a_named_store_handler() => _namedStoreHandler.Independent
        .SelectMany(_ => _.Diagnostics)
        .ShouldNotContain(_ => _.Severity == GenerationDiagnosticSeverity.Error);

    [Fact] void should_report_the_named_store_handler_as_omitted_in_either_roster_order() => _namedStoreHandler.Independent.All(result => result.Diagnostics.Any(_ =>
        _.Code == WolverineDiagnosticCodes.NativeEntryPointOmitted && _.Message.Contains("PlaceOrderHandler", StringComparison.Ordinal))).ShouldBeTrue();

    [Fact] void should_not_emit_the_named_store_command() => _namedStoreHandler.Independent
        .SelectMany(_ => _.Graph.Artifacts)
        .ShouldNotContain(_ => _.Key.Kind == ArtifactKind.Command);

    [Fact] void should_place_the_named_store_artifacts_as_marten_alone_when_marten_is_first() => Placements(_namedStoreHandler.MartenFirst).ShouldEqual(Placements(_namedStoreMartenAlone));
    [Fact] void should_place_the_named_store_artifacts_as_marten_alone_when_wolverine_is_first() => Placements(_namedStoreHandler.WolverineFirst).ShouldEqual(Placements(_namedStoreMartenAlone));

    [Fact] void should_resolve_identical_graphs_for_a_named_store_handler() =>
        JsonSerializer.Serialize(_namedStoreHandler.MartenFirst.Graph).ShouldEqual(JsonSerializer.Serialize(_namedStoreHandler.WolverineFirst.Graph));

    [Theory]
    [InlineData(ArtifactKind.Command, "NotifyCustomer")]
    [InlineData(ArtifactKind.ReadModel, "Order")]
    void should_keep_both_sides_of_the_named_store_scope_row(ArtifactKind kind, string name) =>
        _results["NamedStoreReadModel"].MartenFirst.Graph.Placements.ShouldContain(placement => placement.Artifact.Kind == kind && placement.Artifact.Subject.Value.EndsWith(name, StringComparison.Ordinal));

    const string MartenAloneSource = """
        domain FactParity

        module FactParity

          feature General

            slice StateView Orders

              event OrderPlaced
                file FactParity/Application.cs
                orderId Uuid

              event OrderShipped
                file FactParity/Application.cs
                orderId Uuid

              readmodel Order
                file FactParity/Application.cs
                id Uuid

              reducer OrderSnapshot => Order
                on OrderPlaced
                  file FactParity/Application.cs
                on OrderShipped
                  file FactParity/Application.cs

        """;
    const string MartenAloneDiagnostics = "GEN0004";
    const string MartenAlonePlacements = """
        dotnet://FactParity/FactParity/FactParity.Orders.Order#reducer:Reducer=FactParity//Orders:StateView
        dotnet://FactParity/FactParity/FactParity.Orders.Order:ReadModel=FactParity//Orders:StateView
        dotnet://FactParity/FactParity/FactParity.Orders.OrderPlaced:Event=FactParity//Orders:StateView
        dotnet://FactParity/FactParity/FactParity.Orders.OrderShipped:Event=FactParity//Orders:StateView
        """;

    static Results Generate(params DotNetProjectCompilation[] projects)
    {
        var marten = new MartenScreenplayAdapter();
        var wolverine = new WolverineScreenplayAdapter();
        var runner = new ScreenplayDefinitionGenerator().Generate(
            DotNetAdapterRunner.Run([DotNetAdapterRegistration.For(marten), DotNetAdapterRegistration.For(wolverine)], new DotNetAnalysisContext(projects), new()),
            new() { Domain = "FactParity" });
        return new(
            new CritterStackScreenplayGenerator().Generate(projects, Options),
            new CritterStackScreenplayGenerator([marten, wolverine]).Generate(projects, Options),
            new CritterStackScreenplayGenerator([wolverine, marten]).Generate(projects, Options),
            runner);
    }

    static string Placements(GeneratedScreenplayDefinition result) => string.Join('\n', result.Graph.Placements
        .SelectMany(placement => placement.EffectiveVariants.Select(variant =>
            $"{placement.Artifact.Subject.Value}:{placement.Artifact.Kind}={variant.Placement.Module}/{string.Join('/', variant.Placement.Features)}/{variant.Placement.Slice}:{variant.Placement.SliceKind}"))
        .Order(StringComparer.Ordinal));

    static MetadataReference Package(string source)
    {
        using var image = new MemoryStream();
        CSharpCompilation.Create("Framework", [CSharpSyntaxTree.ParseText(source)], PlatformReferences, new(OutputKind.DynamicallyLinkedLibrary))
            .Emit(image).Success.ShouldBeTrue();
        return MetadataReference.CreateFromImage(image.ToArray());
    }

    static IEnumerable<MetadataReference> PlatformReferences => SharedPlatformReferences.All;

    static DotNetProjectCompilation ProjectFor(string name, string? framework, string application, params MetadataReference[] references)
    {
        SyntaxTree[] trees =
        [
            .. framework is null ? [] : new[] { CSharpSyntaxTree.ParseText(framework, path: $"/workspace/{name}/Framework.cs") },
            CSharpSyntaxTree.ParseText(application, path: $"/workspace/{name}/Application.cs")
        ];
        var compilation = CSharpCompilation.Create(
            name,
            trees,
            [.. PlatformReferences, .. references],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        compilation.GetDiagnostics().Where(_ => _.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();
        return new()
        {
            Name = name,
            ProjectPath = $"/workspace/{name}/{name}.csproj",
            SourceRoot = "/workspace",
            SourceContext = DotNetSourcePaths.Create(
                $"{name}/{name}",
                new() { Version = 1, DisplayRoot = DotNetSourceDisplayRoot.Workspace, CasePolicy = DotNetSourcePathCasePolicy.Ordinal },
                [.. trees.Select(tree => new DotNetSourceDocument
                {
                    SyntaxTree = tree, ProjectRelativePath = Path.GetFileName(tree.FilePath), WorkspaceRelativePath = $"{name}/{Path.GetFileName(tree.FilePath)}"
                })]),
            Compilation = compilation,
            AuthoredSyntaxTrees = trees.ToHashSet()
        };
    }

    sealed record Results(
        GeneratedScreenplayDefinition Combined,
        GeneratedScreenplayDefinition MartenFirst,
        GeneratedScreenplayDefinition WolverineFirst,
        GeneratedScreenplayDefinition Runner)
    {
        public IEnumerable<GeneratedScreenplayDefinition> Independent => [MartenFirst, WolverineFirst, Runner];
    }
}
