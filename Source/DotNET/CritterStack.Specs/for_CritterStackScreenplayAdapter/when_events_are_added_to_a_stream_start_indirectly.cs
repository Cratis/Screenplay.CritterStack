// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.CritterStack.Screenplay.given;

namespace Cratis.CritterStack.Screenplay.for_CritterStackScreenplayAdapter;

public class when_events_are_added_to_a_stream_start_indirectly : a_stream_start_application
{
    const string Placed = "new OrderPlaced(command.Id)";
    const string Confirmed = "new OrderConfirmed(command.Id)";
    const string Signature = "public static IStartStream Handle(PlaceOrder command)";
    const string Start = $"MartenOps.StartStream<Order>(command.Id, {Placed})";

    static readonly Dictionary<string, (string Members, string Operation, string[] Events)> _cases = new()
    {
        ["with"] = ($"{Signature} => {Start}.With({Confirmed});", "With", ["OrderPlaced"]),
        ["with a list"] = ($"{Signature} => {Start}.With(new System.Collections.Generic.List<object> {{ {Confirmed} }});", "With", ["OrderPlaced"]),
        ["array variable"] = ($"{Signature} {{ object[] events = [{Placed}]; return MartenOps.StartStream<Order>(command.Id, events); }}", "StartStream", []),
        ["inline array"] = ($"{Signature} => MartenOps.StartStream<Order>(command.Id, new object[] {{ {Placed} }});", "StartStream", [])
    };

    public static TheoryData<string> Cases => [.. _cases.Keys];

    static DotNetProjectCompilation ProjectFor(string members) => StreamProject(Handlers(members));

    static GenerationDiagnostic[] Unread(string members) =>
    [
        .. Analyze(new CritterStackScreenplayAdapter(), ProjectFor(members)).Diagnostics
            .Where(diagnostic => diagnostic.Code == WolverineDiagnosticCodes.EventStoreOperationOmitted)
    ];

    [Theory]
    [MemberData(nameof(Cases))]
    void should_compile_the_input(string name) => CompilationErrors(ProjectFor(_cases[name].Members)).ShouldBeEmpty();

    [Theory]
    [MemberData(nameof(Cases))]
    void should_list_only_the_directly_passed_events(string name)
    {
        var (members, _, events) = _cases[name];

        ListedEvents(Analyze(new CritterStackScreenplayAdapter(), ProjectFor(members))).SequenceEqual(events).ShouldBeTrue();
    }

    [Theory]
    [MemberData(nameof(Cases))]
    void should_report_the_unread_events_once(string name)
    {
        var (members, operation, _) = _cases[name];
        var diagnostics = Unread(members);

        diagnostics.Length.ShouldEqual(1);
        diagnostics[0].Message.Contains($"through '{operation}',", StringComparison.Ordinal).ShouldBeTrue();
    }

    [Fact] void should_not_report_events_passed_as_values() => Unread($"{Signature} => {Start};").ShouldBeEmpty();

    [Theory]
    [MemberData(nameof(Cases))]
    void should_stay_omitted_by_the_independent_adapters(string name)
    {
        var project = ProjectFor(_cases[name].Members);
        AdapterContribution[] results = [Analyze(new WolverineScreenplayAdapter(), project), Analyze(new WolverineMartenScreenplayAdapter(), project)];

        results.SelectMany(result => result.Facts).ShouldBeEmpty();
        results.SelectMany(result => result.Diagnostics)
            .Where(diagnostic => diagnostic.Code == WolverineDiagnosticCodes.EventStoreOperationOmitted)
            .ShouldBeEmpty();
    }
}
