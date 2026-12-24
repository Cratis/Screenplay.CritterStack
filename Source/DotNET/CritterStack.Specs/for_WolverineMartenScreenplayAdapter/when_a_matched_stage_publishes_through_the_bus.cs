// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.CritterStack.Screenplay.for_FactParity.given;

namespace Cratis.CritterStack.Screenplay.for_WolverineMartenScreenplayAdapter;

public class when_a_matched_stage_publishes_through_the_bus : a_marten_aggregate_workflow
{
    const string StageFramework = """
        namespace Wolverine
        {
            public interface IPolicies { MessageTypePolicies<T> ForMessagesOfType<T>(); }
            public class MessageTypePolicies<T>
            {
                public MessageTypePolicies<T> AddMiddleware<TMiddleware>() => this;
            }
            public sealed partial class WolverineOptions { public IPolicies Policies => null!; }
        }
        namespace Wolverine.Attributes
        {
            public class MiddlewareAttribute(params System.Type[] middlewareTypes) : System.Attribute;
        }
        """;

    const string Publish = "_ = bus.PublishAsync(new AccountAlert());";

    const string Parameters = "(OpenAccount command, Wolverine.IMessageBus bus)";

    static readonly (string Scenario, string Stage, string ExtraTypes, string Attribute)[] _cases =
    [
        ("before", $"public static void Before{Parameters} => {Publish}", "", ""),
        ("validate", $"public static void Validate{Parameters} => {Publish}", "", ""),
        ("after", $"public static void After{Parameters} => {Publish}", "", ""),
        ("finally", $"public static void Finally{Parameters} => {Publish}", "", ""),
        ("middleware before", "", $"public static class Audit {{ public static void Before{Parameters} => {Publish} }}", "[Wolverine.Attributes.Middleware(typeof(Audit))]"),
        ("middleware validate", "", $"public static class Audit {{ public static void Validate{Parameters} => {Publish} }}", "[Wolverine.Attributes.Middleware(typeof(Audit))]"),
        ("message type middleware", "", $"public sealed class Audit {{ public static void Before{Parameters} => {Publish} }} public static class Setup {{ public static void Configure(Wolverine.WolverineOptions options) => options.Policies.ForMessagesOfType<OpenAccount>().AddMiddleware<Audit>(); }}", "")
    ];

    (string Scenario, DotNetProjectCompilation Project)[] _projects = null!;
    (string Scenario, AdapterContribution Result)[] _results = null!;
    AdapterContribution _control = null!;

    static DotNetProjectCompilation Application(string stage, string extraTypes, string attribute) => AggregateProject(
        $$"""
        public sealed record OpenAccount(System.Guid Id);
        public sealed record AccountOpened(System.Guid Id);
        public sealed record Account(System.Guid Id);
        public sealed record AccountAlert;

        {{extraTypes}}

        [Wolverine.Marten.AggregateHandler]
        {{attribute}}
        public class OpenAccountHandler
        {
            {{stage}}
            public static AccountOpened Handle(OpenAccount command, Account account) => new(command.Id);
        }
        """,
        StageFramework);

    void Establish() => _projects = [.. _cases.Select(item => (item.Scenario, Application(item.Stage, item.ExtraTypes, item.Attribute)))];

    void Because()
    {
        _results = [.. _projects.Select(item => (item.Scenario, new WolverineMartenScreenplayAdapter().Analyze(new([item.Project]), new())))];
        _control = new WolverineMartenScreenplayAdapter().Analyze(new([Application("", "", "")]), new());
    }

    [Fact] void should_emit_the_handler_without_a_publishing_stage() => _control.Facts.ShouldNotBeEmpty();
    [Fact] void should_not_emit_partial_facts() => _results.Where(item => item.Result.Facts.Count > 0).Select(item => item.Scenario).ShouldBeEmpty();
    [Fact] void should_report_each_unproved_entry_point() => _results.Where(item =>
        !item.Result.Diagnostics.Select(diagnostic => diagnostic.Code).SequenceEqual(["WOLVERINE0040"])).Select(item => item.Scenario).ShouldBeEmpty();
}
