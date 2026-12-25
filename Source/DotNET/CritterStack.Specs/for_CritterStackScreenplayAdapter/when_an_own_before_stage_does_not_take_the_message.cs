// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_CritterStackScreenplayAdapter;

/// <summary>Wolverine runs every before method of a handler type and sends the outgoing messages it returns.</summary>
public class when_an_own_before_stage_does_not_take_the_message : given.a_wolverine_attribute_middleware_application
{
    const string Source =
        """
        namespace Own
        {
            using Wolverine;
            using Wolverine.Attributes;
            public record ShipOrder;
            public record CancelOrder;
            public record ReturnOrder;
            public record OrderRequest;
            public record OrderAudited;
            public record OrderPrepared;
            public record OrderPublished;
            public record OrderRequested;
            public record OrderChecked;
            public record OrderCancellationAudited;
            public static class ShipOrderHandler
            {
                public static OutgoingMessages Before() => [new OrderAudited()];
                [WolverineBefore]
                public static OutgoingMessages Prepare() => [new OrderPrepared()];
                public static System.Threading.Tasks.Task BeforeAsync(IMessageBus bus) => bus.PublishAsync(new OrderPublished());
                public static void Handle(ShipOrder command) { }
            }
            public static class CancellationHandler
            {
                public static OutgoingMessages Before(CancelOrder command) => [new OrderCancellationAudited()];
                public static void Handle(CancelOrder command) { }
                public static void Handle(ReturnOrder command) { }
            }
            public static class Endpoint
            {
                public static OutgoingMessages Before() => [new OrderRequested()];
                [Wolverine.Http.WolverinePost("/orders")]
                public static void Post(OrderRequest request) { }
            }
            public static class ScopedHandler
            {
                [WolverineBefore(MiddlewareScoping.HttpEndpoints)]
                public static OutgoingMessages Prepare() => [new OrderChecked()];
                public static void Handle(OrderChecked checkedOrder) { }
            }
        }
        """;

    static readonly string[] _sent = ["CancelOrder:OrderCancellationAudited", "OrderRequest:OrderRequested", "ShipOrder:OrderAudited", "ShipOrder:OrderPrepared"];

    DotNetProjectCompilation _project = null!;
    AdapterContribution _combined = null!;
    AdapterContribution _independent = null!;

    void Establish() => _project = CreateProject(Source);

    void Because()
    {
        _combined = Analyze(_project);
        _independent = new WolverineScreenplayAdapter().Analyze(new DotNetAnalysisContext([_project]), new DotNetAdapterOptions());
    }

    static IEnumerable<string> Sent(AdapterContribution result, RelationshipKind kind) => result.Facts.OfType<RelationshipFact>()
        .Where(_ => _.Definition.Key.Kind == kind)
        .Select(_ => $"{Entry(_.Definition.Key.Source)}:{_.Definition.Key.Target.Value.Split('.')[^1]}")
        .Order(StringComparer.Ordinal);

    static string Entry(SubjectId source) => new[] { "ShipOrder", "CancelOrder", "ReturnOrder", "OrderRequest", "Post" }
        .FirstOrDefault(name => source.Value.Contains(name, StringComparison.Ordinal)) is { } found
            ? found.Replace("Post", "OrderRequest", StringComparison.Ordinal)
            : source.Value;

    [Fact] void should_compile() => _project.Compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(_ => _.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();
    [Fact] void should_list_the_messages_in_the_combined_adapter() => Sent(_combined, RelationshipKind.Cascades).ShouldEqual(_sent);
    [Fact] void should_list_the_messages_in_the_independent_adapter() => Sent(_independent, RelationshipKind.Cascades).ShouldEqual(_sent);
    [Fact] void should_list_the_publication_in_the_combined_adapter() => Sent(_combined, RelationshipKind.Publishes).ShouldEqual(["ShipOrder:OrderPublished"]);
    [Fact] void should_list_the_publication_in_the_independent_adapter() => Sent(_independent, RelationshipKind.Publishes).ShouldEqual(["ShipOrder:OrderPublished"]);
}
