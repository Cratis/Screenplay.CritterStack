// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.CritterStack.Screenplay.given;

namespace Cratis.CritterStack.Screenplay.for_FactParity;

public class when_marten_stream_starting_handlers_run_with_the_integration_adapter : a_proved_stream_start
{
    static readonly CritterStackScreenplayOptions _options = new() { Domain = "FactParity" };

    [Theory]
    [MemberData(nameof(Cases))]
    void should_match_the_combined_adapter_in_every_order(string name) =>
        ShouldMatchInEveryOrder(StreamProject(Handlers(Case(name).Members)));

    [Theory]
    [MemberData(nameof(EndpointCases))]
    void should_match_the_combined_endpoint_in_every_order(string name) =>
        ShouldMatchInEveryOrder(StreamProject(Endpoints(EndpointCase(name).Members)));

    static void ShouldMatchInEveryOrder(DotNetProjectCompilation project)
    {
        var combined = new CritterStackScreenplayGenerator().Generate([project], _options);
        var marten = new MartenScreenplayAdapter();
        var wolverine = new WolverineScreenplayAdapter();
        var integration = new WolverineMartenScreenplayAdapter();
        IDotNetScreenplayAdapter[][] rosters =
        [
            [marten, wolverine, integration], [marten, integration, wolverine], [wolverine, marten, integration],
            [wolverine, integration, marten], [integration, marten, wolverine], [integration, wolverine, marten]
        ];

        var composed = rosters.Select(roster => new CritterStackScreenplayGenerator(roster).Generate([project], _options)).ToArray();

        composed.Select(result => result.Source).Distinct().Count().ShouldEqual(1);
        composed.All(result => result.Diagnostics.SequenceEqual(composed[0].Diagnostics)).ShouldBeTrue();
        Artifacts(composed[0]).ShouldEqual(Artifacts(combined));
        HasOnlyTheDocumentedConceptKindDelta(composed[0], combined).ShouldBeTrue();
        Relationships(composed[0]).ShouldEqual(Relationships(combined));
        composed[0].Source.ShouldEqual(combined.Source);
        composed[0].Diagnostics.Count(diagnostic => diagnostic.Code == "WOLVERINE0025")
            .ShouldEqual(combined.Diagnostics.Count(diagnostic => diagnostic.Code == "WOLVERINE0025"));
        composed[0].Diagnostics.Any(diagnostic => diagnostic.Code == "WOLVERINE0040").ShouldBeFalse();
        Commands(composed[0]).Select(command => command.Name).ShouldEqual(["PlaceOrder"]);
    }
}
