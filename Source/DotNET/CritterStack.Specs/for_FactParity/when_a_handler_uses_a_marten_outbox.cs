// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_FactParity;

public class when_a_handler_uses_a_marten_outbox : given.a_marten_aggregate_workflow
{
    const string Application = """
        public sealed record Notify(string Code);
        public sealed record Notification(string Code);

        public static class NotifyHandler
        {
            public static System.Threading.Tasks.ValueTask Handle(Notify message, Wolverine.Marten.IMartenOutbox outbox, Marten.IDocumentSession session)
            {
                outbox.Enroll(session);
                return outbox.PublishAsync(new Notification(message.Code));
            }
        }
        """;

    GeneratedScreenplayDefinition _combined = null!;
    GeneratedScreenplayDefinition _pair = null!;

    void Because()
    {
        var project = AggregateProject(Application);
        var options = new CritterStackScreenplayOptions { Domain = "FactParity" };
        _combined = new CritterStackScreenplayGenerator().Generate([project], options);
        _pair = new CritterStackScreenplayGenerator([new MartenScreenplayAdapter(), new WolverineScreenplayAdapter()]).Generate([project], options);
    }

    [Fact] void should_only_represent_the_inherited_message_bus_effect_in_combined_output() => _combined.Graph.Relationships
        .SelectMany(relationship => relationship.Definitions).Select(relationship => relationship.Key.Kind)
        .Order().ShouldEqual(new[] { RelationshipKind.Handles, RelationshipKind.Publishes }.Order());
    [Fact] void should_not_represent_the_handler_in_pair_output() => _pair.Graph.Artifacts.ShouldBeEmpty();
    [Fact] void should_report_the_omitted_handler_in_pair_output() => _pair.Diagnostics.Count(diagnostic => diagnostic.Code == "WOLVERINE0033").ShouldEqual(1);
}
