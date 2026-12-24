// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.CritterStack.Screenplay.for_FactParity.given;

namespace Cratis.CritterStack.Screenplay.for_WolverineMartenScreenplayAdapter;

public class when_unmatched_stages_are_harmless_or_inert : a_marten_aggregate_workflow
{
    const string Application = """
        public sealed record OpenAccount(System.Guid Id);
        public sealed record AccountOpened(System.Guid Id);
        public sealed record Account(System.Guid Id);
        public sealed record AccountClock;

        public abstract class StageBase
        {
            public static void BeforeAsync(Marten.IDocumentSession session) => session.Events.ArchiveStream(System.Guid.Empty);
            public virtual void Load(Marten.IDocumentSession session) => session.Events.ArchiveStream(System.Guid.Empty);
        }

        public static class Setup
        {
            public static void Configure(Wolverine.Http.WolverineHttpOptions http) => http.AddMiddleware(typeof(External.Audit));
        }

        [Wolverine.Marten.AggregateHandler]
        [Wolverine.Attributes.Middleware(typeof(External.Audit), Scoping = Wolverine.Attributes.MiddlewareScoping.HttpEndpoints)]
        public class OpenAccountHandler : StageBase
        {
            public static void Before() { }
            public static AccountClock BeforeAsync() => new();
            public override void Load(Marten.IDocumentSession session) { }
            private static void Validate(Marten.IDocumentSession session) => session.Events.ArchiveStream(System.Guid.Empty);
            [Wolverine.WolverineIgnore]
            public static void After(Marten.IDocumentSession session) => session.Events.ArchiveStream(System.Guid.Empty);
            [Wolverine.Attributes.WolverineBefore(Scoping = Wolverine.Attributes.MiddlewareScoping.HttpEndpoints)]
            public static void LoadAsync(Marten.IDocumentSession session) => session.Events.ArchiveStream(System.Guid.Empty);

            public static AccountOpened Handle(OpenAccount command, [Wolverine.Marten.WriteAggregate] Account account, AccountClock clock) => new(command.Id);
        }
        """;

    const string StageFramework = """
        namespace Wolverine.Attributes
        {
            public enum MiddlewareScoping { Anywhere, MessageHandlers, HttpEndpoints }
            public abstract class ScopedMiddlewareAttribute : System.Attribute { public MiddlewareScoping Scoping { get; set; } }
            public class WolverineBeforeAttribute : ScopedMiddlewareAttribute;
            public class MiddlewareAttribute(params System.Type[] middlewareTypes) : ScopedMiddlewareAttribute;
        }
        namespace Wolverine.Http
        {
            public class WolverineHttpOptions { public void AddMiddleware(System.Type middlewareType) { } }
        }
        """;

    DotNetProjectCompilation _project = null!;
    AdapterContribution _result = null!;

    void Establish() => _project = AggregateProject(Application, StageFramework, ExternalMiddleware());

    void Because() => _result = new WolverineMartenScreenplayAdapter().Analyze(new([_project]), new());

    [Fact] void should_emit_handler_facts() => _result.Facts.ShouldNotBeEmpty();
    [Fact] void should_not_report_diagnostics() => _result.Diagnostics.ShouldBeEmpty();
}
