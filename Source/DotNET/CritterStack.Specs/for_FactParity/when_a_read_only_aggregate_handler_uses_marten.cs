// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_FactParity;

public class when_a_read_only_aggregate_handler_uses_marten : given.a_marten_aggregate_workflow
{
    const string Application = """
        public sealed record ReviewAccount(System.Guid Id);
        public sealed record AccountPolicy(System.Guid Id);

        public static class ReadOnlyAggregateHandler
        {
            public static void Handle(ReviewAccount message, [Wolverine.Marten.ReadAggregate] AccountPolicy policy) { }
        }
        """;

    readonly CritterStackScreenplayOptions _options = new() { Domain = "FactParity" };
    DotNetProjectCompilation _project = null!;
    GeneratedScreenplayDefinition _combined = null!;
    GeneratedScreenplayDefinition _composed = null!;

    void Establish()
    {
        _project = AggregateProject(Application);
        _combined = new CritterStackScreenplayGenerator().Generate([_project], _options);
    }

    void Because() => _composed = new CritterStackScreenplayGenerator(
        [new MartenScreenplayAdapter(), new WolverineScreenplayAdapter(), new WolverineMartenScreenplayAdapter()]).Generate([_project], _options);

    [Fact] void should_match_the_combined_artifacts() => ArtifactsMatchWithOnlyTheDocumentedDelta(_composed, _combined).ShouldBeTrue();
    [Fact] void should_match_the_combined_relationships() => Relationships(_composed).ShouldEqual(Relationships(_combined));
    [Fact] void should_emit_the_read() => _composed.Graph.Relationships.SelectMany(relationship => relationship.Definitions)
        .Count(relationship => relationship.Key.Kind == RelationshipKind.Reads).ShouldEqual(1);
    [Fact] void should_not_report_an_unproved_entry_point() => _composed.Diagnostics.Any(diagnostic => diagnostic.Code == "WOLVERINE0040").ShouldBeFalse();
}
