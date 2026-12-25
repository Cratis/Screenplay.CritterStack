// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.CritterStack.Screenplay.for_FactParity.given;

namespace Cratis.CritterStack.Screenplay.for_WolverineMartenScreenplayAdapter;

/// <summary>A message type registration reaches HTTP endpoints too, also when its type is not known.</summary>
public class when_endpoint_middleware_is_registered_for_an_open_message_type : a_marten_aggregate_endpoint_workflow
{
    const string PolicyFramework = """
        namespace Wolverine
        {
            public class MessageTypePolicies<T> { public void AddMiddleware<TMiddleware>() { } }
            public interface IPolicies { MessageTypePolicies<T> ForMessagesOfType<T>(); }
            public sealed partial class WolverineOptions { public IPolicies Policies => null!; }
        }
        """;

    const string Application = """
        public sealed record Order(System.Guid Id);
        public sealed record ShipOrder(System.Guid OrderId);
        public sealed record CancelOrder(System.Guid OrderId);
        public sealed record OrderShipped(System.Guid Id);

        public static class ShipEndpoint
        {
            [Wolverine.Http.EmptyResponse, Wolverine.Http.WolverinePost("/ship")]
            public static OrderShipped Post(ShipOrder command, [Wolverine.Http.Marten.Aggregate] Order order) => new(order.Id);
        }
        """;

    const string OpenRegistration = """
        public static class Setup
        {
            public static void Configure<T>(Wolverine.WolverineOptions options) => options.Policies.ForMessagesOfType<T>().AddMiddleware<External.Audit>();
        }
        """;

    const string OtherMessageRegistration = """
        public static class Setup
        {
            public static void Configure(Wolverine.WolverineOptions options) => options.Policies.ForMessagesOfType<CancelOrder>().AddMiddleware<External.Audit>();
        }
        """;

    AdapterContribution _open = null!;
    AdapterContribution _other = null!;
    AdapterContribution _withoutInput = null!;

    void Because()
    {
        _open = Analyze(OpenRegistration);
        _other = Analyze(OtherMessageRegistration);
        _withoutInput = new WolverineMartenScreenplayAdapter().Analyze(
            new([AggregateProject(
                Application.Replace("ShipOrder command, ", string.Empty, StringComparison.Ordinal) + OpenRegistration,
                EndpointFramework + PolicyFramework,
                ExternalMiddleware())]),
            new());
    }

    [Fact] void should_omit_the_endpoint_for_an_open_message_type() => _open.Facts.ShouldBeEmpty();
    [Fact] void should_report_the_omitted_endpoint() => _open.Diagnostics.Select(diagnostic => diagnostic.Code).ShouldContain("WOLVERINE0040");
    [Fact] void should_emit_the_endpoint_for_another_message_type() => _other.Facts.ShouldNotBeEmpty();
    [Fact] void should_not_report_the_endpoint_for_another_message_type() => _other.Diagnostics.Select(diagnostic => diagnostic.Code).ShouldNotContain("WOLVERINE0040");

    [Fact] void should_not_report_the_middleware_on_an_endpoint_without_an_input_type() => _withoutInput.Diagnostics.Where(diagnostic => diagnostic.Severity != GenerationDiagnosticSeverity.Information).Select(diagnostic => diagnostic.Code).ShouldNotContain("WOLVERINE0040");

    static AdapterContribution Analyze(string registration) => new WolverineMartenScreenplayAdapter().Analyze(
        new([AggregateProject(Application + registration, EndpointFramework + PolicyFramework, ExternalMiddleware())]),
        new());
}
