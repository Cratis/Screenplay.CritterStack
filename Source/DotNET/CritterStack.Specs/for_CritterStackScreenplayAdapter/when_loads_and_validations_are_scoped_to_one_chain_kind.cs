// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_CritterStackScreenplayAdapter;

public class when_loads_and_validations_are_scoped_to_one_chain_kind : given.a_wolverine_attribute_middleware_application
{
    const string Source =
        """
        namespace Scoping
        {
            using Wolverine;
            using Wolverine.Attributes;
            public record Command;
            public record Request;
            public record FromLoad;
            public record FromValidate;
            public record FromMiddlewareLoad;
            public record FromMiddlewareValidate;
            public record FromEndpointLoad;
            public record FromEndpointValidate;
            public record NeverSent;
            public static class Audit
            {
                [WolverineBefore(MiddlewareScoping.HttpEndpoints)]
                public static OutgoingMessages Load(Command command) => [new NeverSent()];
                [WolverineBefore(MiddlewareScoping.HttpEndpoints)]
                public static OutgoingMessages Validate(Command command) => [new NeverSent()];
                [WolverineBefore(MiddlewareScoping.MessageHandlers)]
                public static OutgoingMessages LoadAsync(Command command) => [new FromMiddlewareLoad()];
                [WolverineBefore(MiddlewareScoping.MessageHandlers)]
                public static OutgoingMessages ValidateAsync(Command command) => [new FromMiddlewareValidate()];
            }
            [Middleware(typeof(Audit))]
            public static class CommandHandler
            {
                [WolverineBefore(MiddlewareScoping.HttpEndpoints)]
                public static OutgoingMessages Load(Command command) => [new NeverSent()];
                [WolverineBefore(MiddlewareScoping.HttpEndpoints)]
                public static OutgoingMessages Validate(Command command) => [new NeverSent()];
                [WolverineBefore(MiddlewareScoping.MessageHandlers)]
                public static OutgoingMessages LoadAsync(Command command) => [new FromLoad()];
                [WolverineBefore(MiddlewareScoping.MessageHandlers)]
                public static OutgoingMessages ValidateAsync(Command command) => [new FromValidate()];
                public static void Handle(Command command) { }
            }
            public static class Endpoint
            {
                [WolverineBefore(MiddlewareScoping.MessageHandlers)]
                public static OutgoingMessages Load(Request request) => [new NeverSent()];
                [WolverineBefore(MiddlewareScoping.MessageHandlers)]
                public static OutgoingMessages Validate(Request request) => [new NeverSent()];
                [WolverineBefore(MiddlewareScoping.HttpEndpoints)]
                public static OutgoingMessages LoadAsync(Request request) => [new FromEndpointLoad()];
                [WolverineBefore(MiddlewareScoping.HttpEndpoints)]
                public static OutgoingMessages ValidateAsync(Request request) => [new FromEndpointValidate()];
                [Wolverine.Http.WolverinePost("/requests")]
                public static void Post(Request request) { }
            }
        }
        """;

    static string ChainOf(RelationshipFact fact) => new[] { "CommandHandler", "Request" }
        .FirstOrDefault(_ => fact.Definition.Key.Source.Value.Contains(_, StringComparison.Ordinal)) ?? fact.Definition.Key.Source.Value;

    static readonly string[] _sent =
    [
        "CommandHandler>FromLoad",
        "CommandHandler>FromMiddlewareLoad",
        "CommandHandler>FromMiddlewareValidate",
        "CommandHandler>FromValidate",
        "Request>FromEndpointLoad",
        "Request>FromEndpointValidate"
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
    [Fact] void should_cascade_only_what_runs_on_the_chain_from_the_combined_adapter() => Sent(_combined, RelationshipKind.Cascades).ShouldEqual(_sent);
    [Fact] void should_cascade_only_what_runs_on_the_chain_from_the_independent_adapter() => Sent(_independent, RelationshipKind.Cascades).ShouldEqual(_sent);
}
