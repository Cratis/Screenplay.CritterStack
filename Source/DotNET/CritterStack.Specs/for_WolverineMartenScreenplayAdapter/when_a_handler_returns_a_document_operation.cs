// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.CritterStack.Screenplay.given;

namespace Cratis.CritterStack.Screenplay.for_WolverineMartenScreenplayAdapter;

public class when_a_handler_returns_a_document_operation : a_proved_document_operation
{
    [Theory]
    [MemberData(nameof(Cases))]
    void should_emit_the_command_and_its_document_effect(string name)
    {
        var (members, kind, collection, cascades) = Case(name);
        var project = StreamProject(Handlers(members));
        CompilationErrors(project).ShouldBeEmpty();

        var result = Analyze(new WolverineMartenScreenplayAdapter(), project);

        Declared(result, ArtifactKind.Command).ShouldEqual(["PlaceOrder"]);
        Declared(result, ArtifactKind.ReadModel).ShouldEqual(["Order"]);
        Declared(result, ArtifactKind.Event).ShouldBeEmpty();
        result.Facts.OfType<EntryPointFact>().Count().ShouldEqual(1);
        result.Facts.OfType<ArtifactMemberDeclarationFact>()
            .Where(fact => fact.Definition.Member.Artifact.Kind == ArtifactKind.Command)
            .Select(fact => fact.Definition.Member.Name).ShouldEqual(["id"]);
        Targets(result, kind).ShouldEqual(["Order"]);
        result.Facts.OfType<RelationshipFact>().Single(fact => fact.Definition.Key.Kind == kind).Definition.IsCollection.ShouldEqual(collection);
        Targets(result, RelationshipKind.Cascades).ShouldEqual(cascades);
        result.Diagnostics.Any(diagnostic => string.Equals(diagnostic.Code, "WOLVERINE0040", StringComparison.Ordinal)).ShouldBeFalse();
    }

    [Theory]
    [MemberData(nameof(Cases))]
    void should_be_left_to_the_integration_adapter(string name)
    {
        var result = Analyze(new WolverineScreenplayAdapter(), StreamProject(Handlers(Case(name).Members)));

        result.Facts.ShouldBeEmpty();
        result.Diagnostics.Select(diagnostic => diagnostic.Code).ShouldEqual(["WOLVERINE0033"]);
    }
}
