// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.CritterStack.Screenplay.for_FactParity.given;

namespace Cratis.CritterStack.Screenplay.for_WolverineMartenScreenplayAdapter;

public class when_a_write_aggregate_selects_a_natural_key : a_marten_aggregate_endpoint_workflow
{
    const string Application = """
        public sealed record OrderKey(string Value);
        public sealed record OrderRegistered(System.Guid Id, OrderKey Key);
        public abstract class KeyedOrder(OrderKey key)
        {
            [JasperFx.Events.Aggregation.NaturalKey]
            public OrderKey Key { get; } = key;
        }

        public sealed class Order(System.Guid id, OrderKey key) : KeyedOrder(key)
        {
            public System.Guid Id { get; } = id;
            public static Order Create(OrderRegistered registered) => new(registered.Id, registered.Key);
        }

        public sealed record CancelOrder(System.Guid OrderId, OrderKey Key);
        public sealed record ArchiveOrder(System.Guid OrderId);
        public sealed record OrderCancelled(System.Guid Id);
        public sealed record OrderArchived(System.Guid Id);

        [Wolverine.Http.EmptyResponse]
        public static class CancelEndpoint
        {
            [Wolverine.Http.WolverinePut("/cancel")]
            public static OrderCancelled Put(CancelOrder command, [Wolverine.Marten.WriteAggregate__LOOKUP__] Order order) => new(order.Id);
        }

        [Wolverine.Http.EmptyResponse]
        public static class ArchiveEndpoint
        {
            [Wolverine.Http.WolverinePut("/archive")]
            public static OrderArchived Put(ArchiveOrder command, [Wolverine.Marten.WriteAggregate] Order order) => new(order.Id);
        }
        """;

    const string NaturalKeyFramework = """
        namespace JasperFx.Events.Aggregation
        {
            public class NaturalKeyAttribute : System.Attribute;
        }
        """;

    [Theory]
    [InlineData("", true, 0)]
    [InlineData("(NaturalKey = typeof(OrderKey))", false, 1)]
    [InlineData("<OrderKey>", false, 1)]
    void should_emit_only_commands_that_do_not_select_a_natural_key(string lookup, bool emitsCancel, int omissions)
    {
        var result = Analyze(lookup);

        var commands = result.Facts.OfType<ArtifactDeclarationFact>()
            .Where(fact => fact.Definition.Artifact.Kind == ArtifactKind.Command)
            .Select(fact => fact.Definition.Name).Order(StringComparer.Ordinal).ToArray();
        string[] expected = emitsCancel ? ["ArchiveOrder", "CancelOrder"] : ["ArchiveOrder"];
        commands.ShouldEqual(expected);
        result.Diagnostics.Count(diagnostic => diagnostic.Code == WolverineDiagnosticCodes.IntegrationEntryPointOmitted &&
            diagnostic.Subject!.Value.Contains("CancelEndpoint", StringComparison.Ordinal)).ShouldEqual(omissions);
    }

    [Fact]
    void should_report_the_inherited_natural_key_once_for_both_commands() => Analyze(string.Empty).Diagnostics
        .Count(diagnostic => diagnostic.Code == WolverineDiagnosticCodes.NaturalKeyIdentityOmitted).ShouldEqual(1);

    static AdapterContribution Analyze(string lookup)
    {
        var project = AggregateProject(Application.Replace("__LOOKUP__", lookup, StringComparison.Ordinal), EndpointFramework + NaturalKeyFramework);
        return new WolverineMartenScreenplayAdapter().Analyze(new([project]), new());
    }
}
