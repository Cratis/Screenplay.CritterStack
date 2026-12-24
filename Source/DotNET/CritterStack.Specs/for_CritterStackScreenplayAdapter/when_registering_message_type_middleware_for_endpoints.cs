// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_CritterStackScreenplayAdapter;

public class when_registering_message_type_middleware_for_endpoints : given.a_wolverine_attribute_middleware_application
{
    const string Source =
        """
        namespace Microsoft.AspNetCore.Mvc
        {
            public class FromQueryAttribute : System.Attribute;
            public class FromBodyAttribute : System.Attribute;
        }
        namespace Wolverine.Http { public class NotBodyAttribute : System.Attribute; }
        namespace Endpoints
        {
            using Microsoft.AspNetCore.Mvc;
            using Wolverine.Http;
            public interface IAudited;
            public record Body : IAudited;
            public record Query : IAudited;
            public record Explicit : IAudited;
            public record Plain;
            public class Service : IAudited;
            public record Notice;
            public record AnyNotice;
            public sealed class Audit { public static Wolverine.OutgoingMessages Before(IAudited message) => [new Notice()]; }
            public sealed class Everything { public static Wolverine.OutgoingMessages Before(object message) => [new AnyNotice()]; }
            public static class BodyEndpoint { [WolverinePost("/body")] public static void Post(Body body, Marten.IDocumentSession session) => session.Store(body); }
            public static class QueryEndpoint { [WolverinePost("/query")] public static void Post([FromQuery] Query query, Marten.IDocumentSession session) => session.Store(query); }
            public static class ExplicitEndpoint { [WolverinePost("/explicit/{id}")] public static void Post(System.Guid id, [FromBody] Explicit body, Marten.IDocumentSession session) => session.Store(body); }
            public static class PlainEndpoint { [WolverinePost("/plain")] public static void Post(Plain body, Marten.IDocumentSession session) => session.Store(body); }
            public static class RouteEndpoint { [WolverinePost("/route/{id}")] public static void Post(System.Guid id, [NotBody] Service service, Marten.IDocumentSession session) => session.Store(id); }
            public static class Configuration
            {
                public static void Configure(Wolverine.WolverineOptions options)
                {
                    options.Policies.ForMessagesOfType<IAudited>().AddMiddleware<Audit>();
                    options.Policies.ForMessagesOfType<object>().AddMiddleware<Everything>();
                }
            }
        }
        """;

    DotNetProjectCompilation _project = null!;
    AdapterContribution _result = null!;

    void Establish() => _project = CreateProject(Source);

    void Because() => _result = Analyze(_project);

    string[] EndpointsSending(string notice) =>
    [
        .. _result.Facts.OfType<RelationshipFact>()
            .Where(_ => _.Definition.Key.Kind == RelationshipKind.Cascades && _.Definition.Key.Target.Value.EndsWith($".{notice}", StringComparison.Ordinal))
            .Select(_ => _.Definition.Key.Source.Value.Split('.')[^1])
            .Order(StringComparer.Ordinal)
    ];

    [Fact] void should_compile() => _project.Compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(_ => _.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();
    [Fact] void should_apply_to_endpoints_whose_input_type_matches() => EndpointsSending("Notice").ShouldEqual(["Body", "Explicit", "Query"]);
    [Fact] void should_not_apply_to_endpoints_without_an_input_type() => EndpointsSending("AnyNotice").ShouldEqual(["Body", "Explicit", "Plain", "Query"]);
}
