// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_FactParity;

public class when_a_write_model_endpoint_returns_an_events_collection : given.a_marten_aggregate_endpoint_workflow
{
    const string Application = """
        public sealed record Account(System.Guid Id);
        public sealed record Close(System.Guid AccountId);
        public sealed record Sweep(System.Guid AccountId);
        public sealed record Closed(System.Guid Id);
        public sealed record Swept(System.Guid Id);

        public static class CloseEndpoint
        {
            [Wolverine.Http.EmptyResponse, Wolverine.Http.WolverinePost("/close")]
            public static Closed Post(Close command, [Wolverine.Persistence.EventSourcing.WriteModel] Account account) => new(account.Id);
        }
        public static class SweepEndpoint
        {
            [Wolverine.Http.WolverinePost("/sweep")]
            public static (System.Collections.Generic.List<Account>, Swept) Post(Sweep command, [Wolverine.Persistence.EventSourcing.WriteModel] Account account) =>
                ([], new(account.Id));
        }
        """;

    DotNetProjectCompilation _project = null!;
    GeneratedScreenplayDefinition _result = null!;

    void Establish() => _project = EndpointProject(Application);

    void Because() => _result = new CritterStackScreenplayGenerator([new WolverineScreenplayAdapter()])
        .Generate([_project], new() { Domain = "FactParity" });

    [Fact] void should_emit_only_the_single_value_event() => ArtifactNames(_result, ArtifactKind.Event).ShouldEqual(["Closed"]);

    [Fact] void should_report_the_endpoint_with_the_collection() => _result.Diagnostics.Any(diagnostic =>
        diagnostic.Code == "WOLVERINE0033" && diagnostic.Message.Contains("'SweepEndpoint.Post'", StringComparison.Ordinal)).ShouldBeTrue();
}
