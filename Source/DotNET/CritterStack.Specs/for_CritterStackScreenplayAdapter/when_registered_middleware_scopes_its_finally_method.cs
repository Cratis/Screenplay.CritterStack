// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_CritterStackScreenplayAdapter;

/// <summary>Wolverine ignores method scoping on registered middleware, so a scoped finally method still wraps the before stages.</summary>
public class when_registered_middleware_scopes_its_finally_method : given.a_wolverine_attribute_middleware_application
{
    const string Handler = "public record ShipOrder; public static class ShipOrderHandler { public static void Handle(ShipOrder command) { } }";
    const string Endpoint = "public record ShipOrder; public static class ShipOrderEndpoint { [Wolverine.Http.WolverinePost(\"/ship\")] public static void Post(ShipOrder command) { } }";
    const string Scoped = "[WolverineFinally(MiddlewareScoping.HttpEndpoints)] public static void Cleanup() { }";
    const string ScopedToHandlers = "[WolverineFinally(MiddlewareScoping.MessageHandlers)] public static void Cleanup() { }";
    const string ForAll = "options.Policies.AddMiddleware(typeof(Audit));";
    const string ForMessage = "options.Policies.ForMessagesOfType<ShipOrder>().AddMiddleware<Audit>();";
    const string ForEndpoints = "http.AddMiddleware(typeof(Audit));";

    static string Application(string entryPoint, string registration, string stage, string finallyMethod) => $$"""
        namespace Wolverine { public class WolverineIgnoreAttribute : System.Attribute; }
        namespace Registered
        {
            using Wolverine;
            using Wolverine.Attributes;
            public record OrderAudited;
            {{entryPoint}}
            public sealed class Audit
            {
                public static OutgoingMessages {{stage}}(ShipOrder command) => [new OrderAudited()];
                {{finallyMethod}}
            }
            public static class Configuration
            {
                public static void Configure(WolverineOptions options, Wolverine.Http.WolverineHttpOptions http)
                {
                    {{registration}}
                }
            }
        }
        """;

    static readonly (string Name, string Source)[] _cases =
    [
        ("all handlers", Application(Handler, ForAll, "Before", Scoped)),
        ("message type", Application(Handler, ForMessage, "Before", Scoped)),
        ("endpoints", Application(Endpoint, ForEndpoints, "Before", ScopedToHandlers)),
        ("load stage", Application(Handler, ForAll, "Load", Scoped)),
        ("validation stage", Application(Handler, ForAll, "Validate", Scoped)),
        ("no finally method", Application(Handler, ForAll, "Before", string.Empty)),
        ("ignored finally method", Application(Handler, ForAll, "Before", "[WolverineIgnore] public static void Finally() { }"))
    ];

    Dictionary<string, (DotNetProjectCompilation Project, AdapterContribution Combined, AdapterContribution Independent)> _results = null!;

    void Because() => _results = _cases.ToDictionary(_ => _.Name, _ =>
    {
        var project = CreateProject(_.Source);
        return (project, Analyze(project), new WolverineScreenplayAdapter().Analyze(new DotNetAnalysisContext([project]), new DotNetAdapterOptions()));
    });

    static int CascadesIn(AdapterContribution result) => result.Facts.OfType<RelationshipFact>()
        .Count(_ => _.Definition.Key.Kind == RelationshipKind.Cascades && _.Definition.Key.Target.Value.EndsWith(".OrderAudited", StringComparison.Ordinal));

    [Fact] void should_compile() => _results.Values.SelectMany(_ => _.Project.Compilation.GetDiagnostics(TestContext.Current.CancellationToken))
        .Where(_ => _.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();

    [Theory]
    [InlineData("all handlers", 0)]
    [InlineData("message type", 0)]
    [InlineData("endpoints", 0)]
    [InlineData("load stage", 0)]
    [InlineData("validation stage", 0)]
    [InlineData("no finally method", 1)]
    [InlineData("ignored finally method", 1)]
    void should_cascade_only_what_wolverine_sends_from_the_combined_adapter(string name, int count) => CascadesIn(_results[name].Combined).ShouldEqual(count);

    [Theory]
    [InlineData("all handlers", 0)]
    [InlineData("message type", 0)]
    [InlineData("endpoints", 0)]
    [InlineData("load stage", 0)]
    [InlineData("validation stage", 0)]
    [InlineData("no finally method", 1)]
    [InlineData("ignored finally method", 1)]
    void should_cascade_only_what_wolverine_sends_from_the_independent_adapter(string name, int count) => CascadesIn(_results[name].Independent).ShouldEqual(count);
}
