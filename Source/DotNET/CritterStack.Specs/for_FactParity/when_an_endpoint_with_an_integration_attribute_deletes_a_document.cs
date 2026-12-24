// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_FactParity;

public class when_an_endpoint_with_an_integration_attribute_deletes_a_document : given.a_marten_aggregate_endpoint_workflow
{
    const string Application = """
        public sealed record Document(System.Guid Id);
        public sealed record Remove(System.Guid Id);

        public static class RemoveEndpoint
        {
            [Wolverine.Marten.AggregateHandler, Wolverine.Http.WolverineDelete("/documents")]
            public static void Delete(Remove command, Marten.IDocumentSession session) => session.Delete(new Document(command.Id));
        }
        """;

    DotNetProjectCompilation _project = null!;
    AdapterContribution _integration = null!;
    AdapterContribution _wolverine = null!;
    GeneratedScreenplayDefinition[] _composed = null!;

    void Establish() => _project = EndpointProject(Application);

    void Because()
    {
        _integration = new WolverineMartenScreenplayAdapter().Analyze(new([_project]), new());
        _wolverine = new WolverineScreenplayAdapter().Analyze(new([_project]), new());
        _composed = ComposeInEveryOrder(_project);
    }

    [Fact] void should_stay_silent_in_the_integration_adapter() => (_integration.Facts.Count, _integration.Diagnostics.Count).ShouldEqual((0, 0));
    [Fact] void should_be_emitted_by_the_wolverine_adapter() => ArtifactNames(_composed[0], ArtifactKind.Command).ShouldEqual(["Remove"]);

    [Fact] void should_not_be_reported_as_omitted() => _wolverine.Diagnostics
        .Any(diagnostic => string.Equals(diagnostic.Code, "WOLVERINE0033", StringComparison.Ordinal) || string.Equals(diagnostic.Code, "WOLVERINE0040", StringComparison.Ordinal)).ShouldBeFalse();

    [Fact] void should_generate_the_same_source_in_every_order() => _composed.Select(result => result.Source).Distinct().Count().ShouldEqual(1);
}
