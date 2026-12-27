// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_CritterStackScreenplayAdapter;

/// <summary>Wolverine only captures the outgoing messages a before method returns.</summary>
public class when_an_own_before_stage_does_not_return_its_outgoing_messages : given.a_wolverine_attribute_middleware_application
{
    const string Source =
        """
        namespace Unsent
        {
            using Wolverine;
            public record ShipOrder;
            public record CancelOrder;
            public record ReturnOrder;
            public record Audit;
            public record OrderShipped;
            public record OrderCancellationAudited;
            public record OrderReturnAudited;
            public record OrderPublished;
            public record PackOrder;
            public record OrderPacked;
            public record Marker;
            public static class ShipOrderHandler
            {
                public static void Before() { OutgoingMessages unused = [new Audit()]; }
                public static System.Threading.Tasks.Task BeforeAsync(IMessageBus bus)
                {
                    OutgoingMessages unused = [new Audit()];
                    return bus.PublishAsync(new OrderPublished());
                }
                public static OutgoingMessages Handle(ShipOrder command) => [new OrderShipped()];
            }
            public static class CancelOrderHandler
            {
                public static (Marker, OutgoingMessages) Before() => (new Marker(), [new OrderCancellationAudited()]);
                public static void Handle(CancelOrder command) { }
            }
            public static class PackOrderHandler
            {
                public static void Before(PackOrder command) { OutgoingMessages unused = [new Audit()]; }
                public static OutgoingMessages Handle(PackOrder command) => [new OrderPacked()];
            }
            public static class ReturnOrderHandler
            {
                public static System.Threading.Tasks.Task<OutgoingMessages> BeforeAsync() =>
                    System.Threading.Tasks.Task.FromResult<OutgoingMessages>([new OrderReturnAudited()]);
                public static void Handle(ReturnOrder command) { }
            }
        }
        """;

    DotNetProjectCompilation _project = null!;
    AdapterContribution _combined = null!;
    AdapterContribution _independent = null!;

    void Establish() => _project = CreateProject(Source);

    void Because()
    {
        _combined = Analyze(_project);
        _independent = new WolverineScreenplayAdapter().Analyze(new DotNetAnalysisContext([_project]), new DotNetAdapterOptions());
    }

    static IEnumerable<string> Targets(AdapterContribution result, RelationshipKind kind) => result.Facts.OfType<RelationshipFact>()
        .Where(_ => _.Definition.Key.Kind == kind)
        .Select(_ => _.Definition.Key.Target.Value.Split('.')[^1])
        .Distinct()
        .Order(StringComparer.Ordinal);

    [Fact] void should_compile() => _project.Compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(_ => _.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();

    [Theory]
    [InlineData("Audit", false)]
    [InlineData("OrderShipped", true)]
    [InlineData("OrderPacked", true)]
    [InlineData("OrderCancellationAudited", true)]
    [InlineData("OrderReturnAudited", true)]
    void should_list_only_captured_messages_in_the_combined_adapter(string message, bool sent) =>
        Targets(_combined, RelationshipKind.Cascades).Contains(message).ShouldEqual(sent);

    [Theory]
    [InlineData("Audit", false)]
    [InlineData("OrderShipped", true)]
    [InlineData("OrderPacked", true)]
    [InlineData("OrderCancellationAudited", true)]
    [InlineData("OrderReturnAudited", true)]
    void should_list_only_captured_messages_in_the_independent_adapter(string message, bool sent) =>
        Targets(_independent, RelationshipKind.Cascades).Contains(message).ShouldEqual(sent);

    [Fact] void should_list_the_publication_in_the_combined_adapter() => Targets(_combined, RelationshipKind.Publishes).ShouldEqual(["OrderPublished"]);
    [Fact] void should_list_the_publication_in_the_independent_adapter() => Targets(_independent, RelationshipKind.Publishes).ShouldEqual(["OrderPublished"]);
}
