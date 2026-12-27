// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_CritterStackScreenplayAdapter;

public class when_registering_endpoint_middleware_by_message_type : given.a_wolverine_attribute_middleware_application
{
    const string Source =
        """
        namespace Endpoints
        {
            using Wolverine.Http;
            public interface IAudited;
            public record Body : IAudited;
            public record Plain;
            public record Notice;
            public record HandlerCommand : IAudited;
            public sealed class Audit { public static Wolverine.OutgoingMessages Before(IAudited message) => [new Notice()]; }
            public static class BodyEndpoint { [WolverinePost("/body")] public static void Post(Body body, Marten.IDocumentSession session) => session.Store(body); }
            public static class PlainEndpoint { [WolverinePost("/plain")] public static void Post(Plain body, Marten.IDocumentSession session) => session.Store(body); }
            public static class CommandHandler { public static void Handle(HandlerCommand command, Marten.IDocumentSession session) => session.Store(command); }
            public static class Configuration
            {
                public static void Configure(WolverineHttpOptions options) => options.AddMiddlewareByMessageType(typeof(Audit));
            }
        }
        """;

    DotNetProjectCompilation _project = null!;
    AdapterContribution _result = null!;

    void Establish() => _project = CreateProject(Source);

    void Because() => _result = Analyze(_project);

    [Fact] void should_compile() => _project.Compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(_ => _.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();
    [Fact]
    void should_apply_to_endpoints_with_a_matching_input_type_only() => _result.Facts.OfType<RelationshipFact>()
        .Where(_ => _.Definition.Key.Kind == RelationshipKind.Cascades)
        .Select(_ => _.Definition.Key.Source.Value.Split('.')[^1])
        .ShouldEqual(["Body"]);
}
