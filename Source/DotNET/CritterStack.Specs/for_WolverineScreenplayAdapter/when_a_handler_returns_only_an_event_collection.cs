// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.CritterStack.Screenplay.given;

namespace Cratis.CritterStack.Screenplay.for_WolverineScreenplayAdapter;

public class when_a_handler_returns_only_an_event_collection : a_returned_event_collection_application
{
    [Theory]
    [InlineData("Wolverine.Marten.AggregateHandler", "Wolverine.Marten.Events", "[]")]
    [InlineData("Wolverine.Marten.AggregateHandler", "System.Collections.Generic.List<ShipmentLine>", "[]")]
    [InlineData("Wolverine.Persistence.EventSourcing.DeciderFunction", "System.Collections.Generic.List<ShipmentLine>", "[]")]
    [InlineData("Wolverine.Persistence.EventSourcing.DeciderFunction", "object[]", "[]")]
    void should_report_the_handler_and_emit_nothing_for_it(string attribute, string collection, string contents)
    {
        var source = Handler(collection, contents).Replace("Wolverine.Marten.AggregateHandler", attribute, StringComparison.Ordinal);

        var result = new WolverineScreenplayAdapter().Analyze(new([EndpointProject(Types + source)]), new());

        result.Diagnostics.Select(diagnostic => diagnostic.Code).ShouldContainOnly(["WOLVERINE0033"]);
        result.Facts.OfType<ArtifactDeclarationFact>().ShouldBeEmpty();
    }
}
