// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.CritterStack.Screenplay.for_FactParity.given;

namespace Cratis.CritterStack.Screenplay.for_WolverineMartenScreenplayAdapter;

public class when_middleware_is_for_another_message_type : a_marten_aggregate_workflow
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
        """;

    const string Application = """
        public sealed record OpenAccount(System.Guid Id);
        public sealed record CloseAccount(System.Guid Id);
        public sealed record AccountOpened(System.Guid Id);
        public sealed record Account(System.Guid Id);

        public sealed class Audit
        {
            public static void Before(CloseAccount command, Marten.IDocumentSession session) => session.Events.ArchiveStream(command.Id);
        }

        public sealed class Unused
        {
            public static void Before(Marten.IDocumentSession session) => session.Events.ArchiveStream(System.Guid.Empty);
        }

        public static class Setup
        {
            public static void Configure(Wolverine.WolverineOptions options, bool audit)
            {
                options.Policies.ForMessagesOfType<CloseAccount>().AddMiddleware<Audit>();
                options.Policies.ForMessagesOfType<OpenAccount>().AddMiddleware<Unused>();
                if (audit) options.Policies.ForMessagesOfType<CloseAccount>().AddMiddleware<External.Audit>();
            }
        }

        [Wolverine.Marten.AggregateHandler]
        public class OpenAccountHandler
        {
            public static AccountOpened Handle(OpenAccount command, Account account) => new(command.Id);
        }
        """;

    DotNetProjectCompilation _project = null!;
    AdapterContribution _result = null!;

    void Establish() => _project = AggregateProject(Application, StageFramework, ExternalMiddleware());

    void Because() => _result = new WolverineMartenScreenplayAdapter().Analyze(new([_project]), new());

    [Fact] void should_emit_handler_facts() => _result.Facts.ShouldNotBeEmpty();
    [Fact] void should_not_report_diagnostics() => _result.Diagnostics.ShouldBeEmpty();
}
