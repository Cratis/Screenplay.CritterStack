// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_CritterStackScreenplayAdapter;

public class when_unconsumed_loads_publish_through_the_bus : given.a_wolverine_attribute_middleware_application
{
    const string Source =
        """
        namespace Loading
        {
            using Wolverine;
            using Wolverine.Attributes;
            public record Command;
            public record Request;
            public record FromLoad;
            public record FromMiddlewareLoad;
            public record FromEndpointLoad;
            public static class Audit
            {
                public static void LoadAsync(Command command, IMessageBus bus) => bus.PublishAsync(new FromMiddlewareLoad());
            }
            public static class CommandHandler
            {
                public static void Load(Command command, IMessageBus bus) => bus.PublishAsync(new FromLoad());
                public static void Handle(Command command) { }
            }
            [Middleware(typeof(Audit))]
            public static class MiddlewareHandler { public static void Handle(Command command) { } }
            public static class Endpoint
            {
                public static void Load(Request request, IMessageBus bus) => bus.PublishAsync(new FromEndpointLoad());
                [Wolverine.Http.WolverinePost("/requests")]
                public static void Post(Request request) { }
            }
        }
        """;

    static string ChainOf(RelationshipFact fact) => new[] { "CommandHandler", "MiddlewareHandler", "Request" }
        .FirstOrDefault(_ => fact.Definition.Key.Source.Value.Contains(_, StringComparison.Ordinal)) ?? fact.Definition.Key.Source.Value;

    static readonly string[] _published =
    [
        "CommandHandler>FromLoad",
        "MiddlewareHandler>FromMiddlewareLoad",
        "Request>FromEndpointLoad"
    ];


    DotNetProjectCompilation _project = null!;
    AdapterContribution _combined = null!;
    AdapterContribution _independent = null!;

    void Establish() => _project = CreateProject(Source);

    void Because()
    {
        _combined = Analyze(_project);
        _independent = new WolverineScreenplayAdapter().Analyze(new DotNetAnalysisContext([_project]), new DotNetAdapterOptions());
    }

    static IEnumerable<string> Sent(AdapterContribution result, RelationshipKind kind) => result.Facts.OfType<RelationshipFact>()
        .Where(_ => _.Definition.Key.Kind == kind)
        .Select(_ => $"{ChainOf(_)}>{_.Definition.Key.Target.Value.Split('.')[^1]}")
        .Order(StringComparer.Ordinal);

    [Fact] void should_compile() => _project.Compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(_ => _.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();
    [Fact] void should_publish_each_message_once_from_the_combined_adapter() => Sent(_combined, RelationshipKind.Publishes).ShouldEqual(_published);
    [Fact] void should_publish_each_message_once_from_the_independent_adapter() => Sent(_independent, RelationshipKind.Publishes).ShouldEqual(_published);
}
