// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.CritterStack.Screenplay.given;

namespace Cratis.CritterStack.Screenplay.for_CritterStackScreenplayAdapter;

public class when_a_stream_start_is_created_but_not_returned : a_stream_start_application
{
    const string Start = "MartenOps.StartStream<Order>(command.Id, new OrderPlaced(command.Id))";
    const string Signature = "public static OrderAccepted Handle(PlaceOrder command)";
    const string Accepted = "return new OrderAccepted(command.Id);";
    const string Confirmed = "new OrderConfirmed(command.Id)";
    const string AcceptedType = """
        public sealed record OrderAccepted(System.Guid Id);
        public sealed class Registration
        {
            public static implicit operator Registration(StartStream<Order> operation) => new();
        }

        """;

    static readonly Dictionary<string, string> _unused = new()
    {
        ["local that nothing mentions"] = $"{Signature} {{ var unused = {Start}; {Accepted} }}",
        ["discarded"] = $"{Signature} {{ _ = {Start}; {Accepted} }}",
        ["statement on its own"] = $"{Signature} {{ {Start}; {Accepted} }}",
        ["discarded chain over an array"] =
            $"{Signature} {{ _ = MartenOps.StartStream<Order>(command.Id, new object[] {{ new OrderPlaced(command.Id) }}).With({Confirmed}); {Accepted} }}",
        ["unmentioned local with a chain"] = $"{Signature} {{ var unused = {Start}.With({Confirmed}); {Accepted} }}",
        ["statement with a chain"] = $"{Signature} {{ {Start}.With({Confirmed}).With({Confirmed}); {Accepted} }}",
        ["statement with a chain on parentheses"] = $"{Signature} {{ ({Start}).With({Confirmed}); {Accepted} }}",
        ["parenthesized local with a chain"] = $"{Signature} {{ var unused = (({Start}).With({Confirmed})); {Accepted} }}"
    };

    static readonly Dictionary<string, string> _used = new()
    {
        ["returned local"] = $"public static IStartStream Handle(PlaceOrder command) {{ var start = {Start}; return start; }}",
        ["local passed to a helper"] = $"{Signature} {{ var start = {Start}; Keep(start); {Accepted} }} static void Keep(object value) {{ }}",
        ["local with an authored conversion"] = $"{Signature} {{ Registration unused = {Start}; {Accepted} }}",
        ["session stream start"] =
            "public static void Handle(PlaceOrder command, Marten.IDocumentSession session) { session.Events.StartStream(command.Id, new OrderPlaced(command.Id)); }"
    };

    public static TheoryData<string> Unused => [.. _unused.Keys];

    public static TheoryData<string> Used => [.. _used.Keys];

    static DotNetProjectCompilation ProjectFor(string members) => StreamProject(AcceptedType + Handlers(members));

    static AdapterContribution Combined(string members) => Analyze(new CritterStackScreenplayAdapter(), ProjectFor(members));

    [Theory]
    [MemberData(nameof(Unused))]
    void should_compile_the_input(string name) => CompilationErrors(ProjectFor(_unused[name])).ShouldBeEmpty();

    [Theory]
    [MemberData(nameof(Used))]
    void should_compile_the_used_input(string name) => CompilationErrors(ProjectFor(_used[name])).ShouldBeEmpty();

    [Theory]
    [MemberData(nameof(Unused))]
    void should_not_list_the_event(string name) => ListedEvents(Combined(_unused[name])).ShouldBeEmpty();

    [Theory]
    [MemberData(nameof(Unused))]
    void should_not_produce_the_event(string name) => Targets(Combined(_unused[name]), RelationshipKind.Produces).ShouldBeEmpty();

    [Theory]
    [MemberData(nameof(Unused))]
    void should_not_start_a_stream(string name) => Targets(Combined(_unused[name]), RelationshipKind.StartsStream).ShouldBeEmpty();

    [Theory]
    [MemberData(nameof(Unused))]
    void should_not_report_an_unlinked_event(string name) =>
        Combined(_unused[name]).Diagnostics.Where(diagnostic => diagnostic.Code == WolverineDiagnosticCodes.ProductionLinkOmitted).ShouldBeEmpty();

    [Theory]
    [MemberData(nameof(Unused))]
    void should_not_report_unread_events(string name) =>
        Combined(_unused[name]).Diagnostics.Where(diagnostic => diagnostic.Code == WolverineDiagnosticCodes.EventStoreOperationOmitted).ShouldBeEmpty();

    [Theory]
    [MemberData(nameof(Unused))]
    void should_keep_the_cascade(string name) => Targets(Combined(_unused[name]), RelationshipKind.Cascades).ShouldContainOnly("OrderAccepted");

    [Theory]
    [MemberData(nameof(Used))]
    void should_keep_listing_the_event(string name) => ListedEvents(Combined(_used[name])).ShouldContainOnly("OrderPlaced");

    [Fact]
    void should_not_report_a_discarded_stream_start_with_an_array() =>
        Combined($"{Signature} {{ _ = MartenOps.StartStream<Order>(command.Id, new object[] {{ new OrderPlaced(command.Id) }}); {Accepted} }}")
            .Diagnostics.Where(diagnostic => diagnostic.Code == WolverineDiagnosticCodes.EventStoreOperationOmitted).ShouldBeEmpty();

    [Theory]
    [MemberData(nameof(Unused))]
    void should_stay_omitted_by_the_wolverine_adapter(string name)
    {
        var result = Analyze(new WolverineScreenplayAdapter(), ProjectFor(_unused[name]));

        result.Facts.ShouldBeEmpty();
        result.Diagnostics.Select(diagnostic => diagnostic.Code).ShouldContain(WolverineDiagnosticCodes.NativeEntryPointOmitted);
    }

    [Theory]
    [MemberData(nameof(Unused))]
    void should_not_be_emitted_by_the_integration_adapter(string name) =>
        Analyze(new WolverineMartenScreenplayAdapter(), ProjectFor(_unused[name])).Facts.ShouldBeEmpty();
}
