// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.CritterStack.Screenplay.given;

namespace Cratis.CritterStack.Screenplay.for_WolverineMartenScreenplayAdapter;

public class when_a_handler_returns_an_unread_event_collection : a_returned_event_collection_application
{
    [Theory]
    [InlineData("Wolverine.Marten.Events")]
    [InlineData("System.Collections.Generic.List<ShipmentLine>")]
    [InlineData("ShipmentLines")]
    void should_report_the_handler_and_emit_no_event(string collection)
    {
        var project = EndpointProject(Types + Handler($"({collection}, OrderShipped)", "([], new(command.OrderId))"));

        var result = new WolverineMartenScreenplayAdapter().Analyze(new([project]), new());

        result.Diagnostics.Count(diagnostic => diagnostic.Code == "WOLVERINE0040").ShouldEqual(1);
        result.Facts.OfType<ArtifactDeclarationFact>().Any(fact => fact.Definition.Artifact.Kind == ArtifactKind.Event).ShouldBeFalse();
    }

    [Theory]
    [InlineData("Wolverine.Marten.Events")]
    [InlineData("System.Collections.Generic.List<ShipmentLine>")]
    [InlineData("object[]")]
    void should_report_a_sole_collection_and_emit_nothing_for_it(string collection)
    {
        var project = EndpointProject(Types + Handler(collection, "[]"));

        var result = new WolverineMartenScreenplayAdapter().Analyze(new([project]), new());

        result.Diagnostics.Select(diagnostic => diagnostic.Code).ShouldContainOnly(["WOLVERINE0040"]);
        result.Facts.OfType<ArtifactDeclarationFact>().ShouldBeEmpty();
    }
}
