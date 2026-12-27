// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.CritterStack.Screenplay.given;

namespace Cratis.CritterStack.Screenplay.for_CritterStackScreenplayAdapter;

public class when_a_stream_identity_is_an_authored_type : a_stream_start_application
{
    const string Identities = """
        public readonly record struct OrderId(System.Guid Value)
        {
            public static implicit operator System.Guid(OrderId id) => id.Value;
        }
        public readonly record struct OrderKey(string Value)
        {
            public static implicit operator string(OrderKey key) => key.Value;
        }
        public sealed record PlaceTypedOrder(OrderId Id);
        public sealed record PlaceKeyedOrder(OrderKey Key, System.Guid Id);

        """;

    static readonly Dictionary<string, (string Members, string Identity)> _cases = new()
    {
        ["returned stream start"] = (
            "public static IStartStream Handle(PlaceTypedOrder command) => MartenOps.StartStream<Order>(command.Id, new OrderPlaced(command.Id));",
            "OrderId"),
        ["session append"] = (
            "public static void Handle(PlaceTypedOrder command, Marten.IDocumentSession session) => session.Events.Append(command.Id, new OrderPlaced(command.Id));",
            "OrderId"),
        ["string key"] = (
            "public static IStartStream Handle(PlaceKeyedOrder command) => MartenOps.StartStream<Order>(command.Key, new OrderPlaced(command.Id));",
            "OrderKey")
    };

    public static TheoryData<string> Cases => [.. _cases.Keys];

    static DotNetProjectCompilation ProjectFor(string members) => StreamProject(Identities + Handlers(members));

    static AdapterContribution Combined(string members) => Analyze(new CritterStackScreenplayAdapter(), ProjectFor(members));

    [Theory]
    [MemberData(nameof(Cases))]
    void should_compile_the_input(string name) => CompilationErrors(ProjectFor(_cases[name].Members)).ShouldBeEmpty();

    [Theory]
    [MemberData(nameof(Cases))]
    void should_list_only_the_event(string name) => ListedEvents(Combined(_cases[name].Members)).ShouldContainOnly("OrderPlaced");

    [Theory]
    [MemberData(nameof(Cases))]
    void should_not_report_the_identity_as_an_unlinked_event(string name)
    {
        var (members, identity) = _cases[name];

        Combined(members).Diagnostics
            .Where(diagnostic => diagnostic.Code == WolverineDiagnosticCodes.ProductionLinkOmitted &&
                diagnostic.Message.Contains($"'{identity}'", StringComparison.Ordinal))
            .ShouldBeEmpty();
    }

    [Fact]
    void should_read_an_identity_type_passed_as_an_event() =>
        ListedEvents(Combined("public static IStartStream Handle(PlaceOrder command) => MartenOps.StartStream<Order>(command.Id, new OrderId(command.Id));"))
            .ShouldContainOnly("OrderId");

    [Theory]
    [MemberData(nameof(Cases))]
    void should_stay_omitted_by_the_wolverine_adapter(string name) =>
        Analyze(new WolverineScreenplayAdapter(), ProjectFor(_cases[name].Members)).Facts.ShouldBeEmpty();

    [Theory]
    [MemberData(nameof(Cases))]
    void should_not_declare_the_identity_as_an_event_in_the_integration_adapter(string name)
    {
        var (members, identity) = _cases[name];

        Declared(Analyze(new WolverineMartenScreenplayAdapter(), ProjectFor(members)), ArtifactKind.Event).ShouldNotContain(identity);
    }
}
