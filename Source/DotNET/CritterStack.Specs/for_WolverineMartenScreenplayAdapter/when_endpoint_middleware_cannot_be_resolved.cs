// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.CritterStack.Screenplay.for_FactParity.given;

namespace Cratis.CritterStack.Screenplay.for_WolverineMartenScreenplayAdapter;

public class when_endpoint_middleware_cannot_be_resolved : a_marten_aggregate_endpoint_workflow
{
    const string PolicyFramework = """
        namespace Wolverine
        {
            public interface IPolicies { void AddMiddleware<TMiddleware>(); }
            public sealed partial class WolverineOptions { public IPolicies Policies => null!; }
        }
        """;

    const string Application = """
        public sealed record Order(System.Guid Id);
        public sealed record ShipOrder(System.Guid OrderId);
        public sealed record OrderShipped(System.Guid Id);

        public static class ShipEndpoint
        {
            [Wolverine.Http.EmptyResponse, Wolverine.Http.WolverinePost("/ship")]
            public static OrderShipped Post(ShipOrder command, [Wolverine.Http.Marten.Aggregate] Order order) => new(order.Id);
        }
        """;

    const string HttpRegistration = """
        public static class Setup
        {
            public static void Configure(Wolverine.Http.WolverineHttpOptions options, bool audit)
            {
                if (audit) options.AddMiddleware<External.Audit>();
            }
        }
        """;

    const string HandlerRegistration = """
        public static class Setup
        {
            public static void Configure(Wolverine.WolverineOptions options, bool audit)
            {
                if (audit) options.Policies.AddMiddleware<External.Audit>();
            }
        }
        """;

    AdapterContribution _http = null!;
    AdapterContribution _handlerOnly = null!;

    void Because()
    {
        _http = Analyze(HttpRegistration);
        _handlerOnly = Analyze(HandlerRegistration);
    }

    [Fact] void should_omit_the_endpoint_for_an_http_registration() => _http.Facts.ShouldBeEmpty();
    [Fact] void should_report_the_omitted_endpoint() => _http.Diagnostics.Select(diagnostic => diagnostic.Code).ShouldEqual(["WOLVERINE0040"]);
    [Fact] void should_emit_the_endpoint_for_a_handler_registration() => _handlerOnly.Facts.ShouldNotBeEmpty();
    [Fact] void should_not_report_the_endpoint_for_a_handler_registration() => _handlerOnly.Diagnostics
        .Any(diagnostic => diagnostic.Code == "WOLVERINE0040").ShouldBeFalse();

    static AdapterContribution Analyze(string registration) => new WolverineMartenScreenplayAdapter().Analyze(
        new([AggregateProject(Application + registration, EndpointFramework + PolicyFramework, ExternalMiddleware())]),
        new());
}
