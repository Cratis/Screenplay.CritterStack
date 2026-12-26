// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_CritterStackScreenplayAdapter;

/// <summary>Wolverine ignores method scoping on registered middleware, but honours it on [Middleware] and on an entry point's own type.</summary>
public class when_registered_middleware_scopes_its_stages : given.a_wolverine_attribute_middleware_application
{
    static readonly (string Stage, string Attribute, string Method)[] _stages =
    [
        ("before", "WolverineBefore", "public static OutgoingMessages Before(ShipOrder command) => [new OrderAudited()];"),
        ("attributed before", "WolverineBefore", "public static OutgoingMessages Prepare(ShipOrder command) => [new OrderAudited()];"),
        ("load", "WolverineBefore", "public static OutgoingMessages Load(ShipOrder command) => [new OrderAudited()];"),
        ("validate", "WolverineBefore", "public static OutgoingMessages Validate(ShipOrder command) => [new OrderAudited()];"),
        ("unreadable", "WolverineBefore", "public static OutgoingMessages Before(ShipOrder command) => Build(); static OutgoingMessages Build() => new();"),
        ("after", "WolverineAfter", "public static System.Threading.Tasks.Task After(ShipOrder command, IMessageBus bus) => bus.PublishAsync(new OrderAudited());"),
        ("exception", "WolverineOnException", "public static OrderAudited OnException(System.Exception error, ShipOrder command) => new();")
    ];

    static readonly string[] _registered = ["handler", "message type", "endpoint"];
    static readonly string[] _scopeHonoured = ["attribute on handler", "attribute on endpoint", "own handler", "own endpoint"];

    Dictionary<string, (DotNetProjectCompilation Project, string Outcome)> _results = null!;

    void Because() => _results = (from stage in _stages
                                  from route in _registered.Concat(_scopeHonoured)
                                  from mode in new[] { "scoped", "unscoped", "absent", "ignored" }
                                  select (Name: $"{stage.Stage}, {route}, {mode}", Source: Application(route, mode, stage.Attribute, stage.Method)))
        .ToDictionary(_ => _.Name, _ =>
        {
            var project = CreateProject(_.Source);
            var independent = new WolverineScreenplayAdapter().Analyze(new DotNetAnalysisContext([project]), new DotNetAdapterOptions());
            return (project, $"{Outcome(Analyze(project))} | {Outcome(independent)}");
        });

    static string Application(string route, string mode, string attribute, string method)
    {
        var isEndpoint = route.EndsWith("endpoint", StringComparison.Ordinal);
        var isOwn = route.StartsWith("own", StringComparison.Ordinal);
        var otherChain = isEndpoint ? "MessageHandlers" : "HttpEndpoints";
        var stage = mode switch
        {
            "scoped" => $"[{attribute}(MiddlewareScoping.{otherChain})] {method}",
            "unscoped" => $"[{attribute}] {method}",
            "ignored" => $"[WolverineIgnore, {attribute}] {method}",
            _ => string.Empty
        };
        var middlewareAttribute = route.StartsWith("attribute", StringComparison.Ordinal) ? "[Middleware(typeof(Audit))]" : string.Empty;
        var entryPoint = isEndpoint
            ? "[Wolverine.Http.WolverinePost(\"/ship\")] public static void Post(ShipOrder command) { }"
            : "public static void Handle(ShipOrder command) { }";
        var registration = route switch
        {
            "handler" => "options.Policies.AddMiddleware(typeof(Audit));",
            "message type" => "options.Policies.ForMessagesOfType<ShipOrder>().AddMiddleware<Audit>();",
            "endpoint" => "http.AddMiddleware(typeof(Audit));",
            _ => string.Empty
        };

        return $$"""
            namespace Wolverine
            {
                public class WolverineIgnoreAttribute : System.Attribute;
            }
            namespace Wolverine.Attributes
            {
                public class WolverineOnExceptionAttribute(MiddlewareScoping scoping = MiddlewareScoping.Anywhere) : ScopedMiddlewareAttribute(scoping);
            }
            namespace Registered
            {
                using Wolverine;
                using Wolverine.Attributes;
                public record ShipOrder;
                public record OrderAudited;
                {{middlewareAttribute}}
                public static class {{(isEndpoint ? "ShipOrderEndpoint" : "ShipOrderHandler")}}
                {
                    {{(isOwn ? stage : string.Empty)}}
                    {{entryPoint}}
                }
                public sealed class Audit
                {
                    {{(isOwn ? string.Empty : stage)}}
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
    }

    static string Outcome(AdapterContribution result)
    {
        var cascades = result.Facts.OfType<RelationshipFact>()
            .Count(_ => _.Definition.Key.Kind == RelationshipKind.Cascades && _.Definition.Key.Target.Value.EndsWith(".OrderAudited", StringComparison.Ordinal));
        return $"{cascades}:{string.Join(',', result.Diagnostics.Select(_ => _.Code).Order(StringComparer.Ordinal))}";
    }

    string[] StagesWhere(string[] routes, string mode, string expected) =>
        [.. from stage in _stages
            from route in routes
            where _results[$"{stage.Stage}, {route}, {mode}"].Outcome != _results[$"{stage.Stage}, {route}, {expected}"].Outcome
            select $"{stage.Stage}, {route}"];

    [Fact] void should_compile() => _results.Values.SelectMany(_ => _.Project.Compilation.GetDiagnostics(TestContext.Current.CancellationToken))
        .Where(_ => _.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();

    [Fact] void should_see_every_stage_of_registered_middleware() =>
        StagesWhere(_registered, "unscoped", "absent").Length.ShouldEqual(_stages.Length * _registered.Length);

    [Fact] void should_see_every_unscoped_stage_of_attribute_middleware_and_own_stages() =>
        StagesWhere(_scopeHonoured, "unscoped", "absent").Length.ShouldEqual(_stages.Length * _scopeHonoured.Length);

    [Fact] void should_ignore_scoping_on_registered_middleware() => StagesWhere(_registered, "scoped", "unscoped").ShouldBeEmpty();

    [Fact] void should_honour_scoping_on_attribute_middleware_and_own_stages() => StagesWhere(_scopeHonoured, "scoped", "absent").ShouldBeEmpty();

    [Fact] void should_not_run_an_ignored_stage() => StagesWhere([.. _registered, .. _scopeHonoured], "ignored", "absent").ShouldBeEmpty();
}
