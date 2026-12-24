// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_CritterStackScreenplayAdapter;

public class when_stages_return_values : given.a_wolverine_attribute_middleware_application
{
    const string Source =
        """
        namespace Returns
        {
            using System.Collections.Generic;
            using System.Threading.Tasks;
            using Wolverine;
            using Wolverine.Attributes;
            public record Command;
            public record Request;
            public record Data;
            public record FromBefore;
            public record FromLoad;
            public record FromMiddlewareBefore;
            public record FromEndpointBefore;
            public record PlainBefore;
            public record PlainLoad;
            public record TupleBefore;
            public record SequenceBefore;
            public record TaskBefore;
            public record PlainAfter;
            public record SequenceAfter;
            public record OutgoingAfter;
            public record PlainPostProcess;
            public record PlainFinally;
            public record OutgoingFinally;
            public record PlainAfterCommit;
            public record OutgoingAfterCommit;
            public record PlainMiddleware;
            public record OutgoingMiddlewareAfter;
            public record PlainEndpoint;
            public record OutgoingEndpointAfter;
            public static class Audit
            {
                public static (Data, OutgoingMessages) Before(Command command) => (new(), [new FromMiddlewareBefore()]);
                public static PlainMiddleware Load(Command command) => new();
                public static OutgoingMessages After(Command command) => [new OutgoingMiddlewareAfter()];
                public static PlainMiddleware Finally(Command command) => new();
            }
            [Middleware(typeof(Audit))]
            public static class CommandHandler
            {
                public static OutgoingMessages Before(Command command) => [new FromBefore()];
                public static Task<(Data, OutgoingMessages)> LoadAsync(Command command) => Task.FromResult<(Data, OutgoingMessages)>((new(), [new FromLoad()]));
                public static PlainBefore BeforeAsync(Command command) => new();
                public static PlainLoad Load(Command command) => new();
                [WolverineBefore]
                public static (Data, TupleBefore) Prepare(Command command) => (new(), new());
                [WolverineBefore]
                public static IEnumerable<SequenceBefore> Sequence(Command command) => [new()];
                [WolverineBefore]
                public static Task<TaskBefore> Later(Command command) => Task.FromResult(new TaskBefore());
                public static PlainAfter After(Command command) => new();
                [WolverineAfter]
                public static SequenceAfter[] Many(Command command) => [new()];
                [WolverineAfter]
                public static OutgoingMessages Outgoing(Command command) => [new OutgoingAfter()];
                public static PlainPostProcess PostProcess(Command command) => new();
                public static PlainFinally Finally(Command command) => new();
                public static OutgoingMessages FinallyAsync(Command command) => [new OutgoingFinally()];
                public static PlainAfterCommit AfterCommit(Command command) => new();
                public static OutgoingMessages AfterCommitAsync(Command command) => [new OutgoingAfterCommit()];
                public static void Handle(Command command, Data data) { }
            }
            public static class Endpoint
            {
                public static OutgoingMessages Before(Request request) => [new FromEndpointBefore()];
                public static PlainEndpoint Load(Request request) => new();
                public static OutgoingMessages After(Request request) => [new OutgoingEndpointAfter()];
                [Wolverine.Http.WolverinePost("/requests")]
                public static void Post(Request request) { }
            }
        }
        """;

    static readonly string[] _sent = ["FromBefore", "FromEndpointBefore", "FromLoad", "FromMiddlewareBefore"];

    DotNetProjectCompilation _project = null!;
    AdapterContribution _combined = null!;
    AdapterContribution _independent = null!;

    void Establish() => _project = CreateProject(Source);

    void Because()
    {
        _combined = Analyze(_project);
        _independent = new WolverineScreenplayAdapter().Analyze(new DotNetAnalysisContext([_project]), new DotNetAdapterOptions());
    }

    static IEnumerable<string> Cascaded(AdapterContribution result) => result.Facts.OfType<RelationshipFact>()
        .Where(_ => _.Definition.Key.Kind is RelationshipKind.Cascades or RelationshipKind.Publishes)
        .Select(_ => _.Definition.Key.Target.Value.Split('.')[^1])
        .Distinct(StringComparer.Ordinal)
        .Order(StringComparer.Ordinal);

    [Fact] void should_compile() => _project.Compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(_ => _.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();
    [Fact] void should_cascade_only_what_the_combined_adapter_sees_wolverine_send() => Cascaded(_combined).ShouldEqual(_sent);
    [Fact] void should_cascade_only_what_the_independent_adapter_sees_wolverine_send() => Cascaded(_independent).ShouldEqual(_sent);
}
