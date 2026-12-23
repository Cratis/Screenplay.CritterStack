// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.CritterStack.Screenplay.for_FactParity.given;

namespace Cratis.CritterStack.Screenplay.for_WolverineMartenScreenplayAdapter;

public class when_an_unmatched_stage_has_an_unproved_effect : a_marten_aggregate_workflow
{
    const string StageFramework = """
        namespace Wolverine { public enum HandlerContinuation { Continue, Stop } }
        namespace Wolverine.Attributes
        {
            public abstract class ScopedMiddlewareAttribute : System.Attribute;
            public class WolverineOnExceptionAttribute : ScopedMiddlewareAttribute;
            public class MiddlewareAttribute(params System.Type[] middlewareTypes) : System.Attribute;
        }
        """;

    const string Archive = "session.Events.ArchiveStream(System.Guid.Empty);";

    static readonly (string Scenario, string Stage, string HandlerBase, string ExtraTypes, string Attribute)[] _cases =
    [
        ("session-only validation", $"public static void Validate(Marten.IDocumentSession session) => {Archive}", "", "", ""),
        ("session-first before stage", $"public static void Before(Marten.IDocumentSession session, OpenAccount command) => {Archive}", "", "", ""),
        ("exception stage without message", $"public static void OnException(System.Exception exception, Marten.IDocumentSession session) => {Archive}", "", "", ""),
        ("inherited instance stage", "", ": StageBase", $"public abstract class StageBase {{ public void Before(Marten.IDocumentSession session) => {Archive} }}", ""),
        ("publication", "public static void Before(Wolverine.IMessageBus bus) => _ = bus.PublishAsync(new AccountAlert());", "", "public sealed record AccountAlert;", ""),
        ("handler continuation", "public static Wolverine.HandlerContinuation Validate(Marten.IDocumentSession session) => Wolverine.HandlerContinuation.Stop;", "", "", ""),
        ("validation messages", "public static string[] Validate(Marten.IDocumentSession session) => [\"invalid\"];", "", "", ""),
        ("middleware validation", "", "", $"public static class Audit {{ public static void Validate(Marten.IDocumentSession session) => {Archive} }}", "[Wolverine.Attributes.Middleware(typeof(Audit))]"),
        ("exception attribute on a renamed stage", $"[Wolverine.Attributes.WolverineOnException] public static void Recover(System.Exception exception, Marten.IDocumentSession session) => {Archive}", "", "", "")
    ];

    (string Scenario, DotNetProjectCompilation Project)[] _projects = null!;
    (string Scenario, AdapterContribution Result)[] _results = null!;

    static string Application(string stage, string handlerBase, string extraTypes, string attribute) => $$"""
        public sealed record OpenAccount(System.Guid Id);
        public sealed record AccountOpened(System.Guid Id);
        public sealed record Account(System.Guid Id);

        {{extraTypes}}

        [Wolverine.Marten.AggregateHandler]
        {{attribute}}
        public class OpenAccountHandler {{handlerBase}}
        {
            {{stage}}
            public static AccountOpened Handle(OpenAccount command, Account account) => new(command.Id);
        }
        """;

    void Establish() => _projects =
    [
        .. _cases.Select(item => (item.Scenario, AggregateProject(Application(item.Stage, item.HandlerBase, item.ExtraTypes, item.Attribute), StageFramework)))
    ];

    void Because() => _results = [.. _projects.Select(item => (item.Scenario, new WolverineMartenScreenplayAdapter().Analyze(new([item.Project]), new())))];

    [Fact] void should_not_emit_partial_facts() => _results.Where(item => item.Result.Facts.Count > 0).Select(item => item.Scenario).ShouldBeEmpty();
    [Fact] void should_report_each_unproved_entry_point() => _results.Where(item =>
        !item.Result.Diagnostics.Select(diagnostic => diagnostic.Code).SequenceEqual(["WOLVERINE0040"])).Select(item => item.Scenario).ShouldBeEmpty();
}
