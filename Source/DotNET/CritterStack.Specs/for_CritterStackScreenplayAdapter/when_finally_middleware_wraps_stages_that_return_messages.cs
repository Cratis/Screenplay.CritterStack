// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_CritterStackScreenplayAdapter;

public class when_finally_middleware_wraps_stages_that_return_messages : given.a_wolverine_attribute_middleware_application
{
    const string Source =
        """
        namespace Wolverine.Attributes { public class WolverineIgnoreAttribute : System.Attribute; }
        namespace Wrapped
        {
            using System.Threading.Tasks;
            using Wolverine;
            using Wolverine.Attributes;
            public record Attributed;
            public record Typed;
            public record Inherited;
            public record Policed;
            public record Unwrapped;
            public record Scoped;
            public record Ignored;
            public record Own;
            public record Unreadable;
            public record Request;
            public record FromAttributeBefore;
            public record FromAttributeLoad;
            public record FromAttributeValidate;
            public record FromTyped;
            public record FromInherited;
            public record FromPolicy;
            public record FromHttpPolicy;
            public record FromPlain;
            public record FromScoped;
            public record FromIgnored;
            public record FromHandlerType;
            public record FromEndpointType;
            public static class AttributeAudit
            {
                [WolverineBefore]
                public static OutgoingMessages Unreadable(Attributed command)
                {
                    var messages = new OutgoingMessages();
                    messages.Add(new FromAttributeBefore());
                    return messages;
                }
                public static OutgoingMessages Before(Attributed command) => [new FromAttributeBefore()];
                public static OutgoingMessages Load(Attributed command) => [new FromAttributeLoad()];
                public static OutgoingMessages Validate(Attributed command) => [new FromAttributeValidate()];
                public static void Finally() { }
            }
            public sealed class TypedAudit
            {
                public static OutgoingMessages Load(Typed command) => [new FromTyped()];
                [WolverineFinally]
                public static void Cleanup(Own unrelated) { }
            }
            public class AuditBase { public Task FinallyAsync() => Task.CompletedTask; }
            public class InheritedAudit : AuditBase
            {
                public OutgoingMessages Before(Inherited command) => [new FromInherited()];
            }
            public static class PolicyAudit
            {
                public static OutgoingMessages Before(Policed command) => [new FromPolicy()];
                public static void Finally() { }
            }
            public static class HttpPolicyAudit
            {
                public static OutgoingMessages Before(Request request) => [new FromHttpPolicy()];
                public static void Finally() { }
            }
            public static class PlainAudit
            {
                public static OutgoingMessages Before(Unwrapped command) => [new FromPlain()];
            }
            public static class UnreadableAudit
            {
                public static OutgoingMessages Before(Unreadable command)
                {
                    var messages = new OutgoingMessages();
                    messages.Add(new FromPlain());
                    return messages;
                }
            }
            public static class ScopedAudit
            {
                public static OutgoingMessages Before(Scoped command) => [new FromScoped()];
                [WolverineFinally(MiddlewareScoping.HttpEndpoints)]
                public static void Cleanup() { }
            }
            public static class IgnoredAudit
            {
                public static OutgoingMessages Before(Ignored command) => [new FromIgnored()];
                [WolverineIgnore]
                public static void Finally() { }
            }
            [Middleware(typeof(AttributeAudit))]
            public static class AttributedHandler { public static void Handle(Attributed command) { } }
            public static class TypedHandler { public static void Handle(Typed command) { } }
            [Middleware(typeof(InheritedAudit))]
            public static class InheritedHandler { public static void Handle(Inherited command) { } }
            [Middleware(typeof(UnreadableAudit))]
            public static class UnreadableHandler { public static void Handle(Unreadable command) { } }
            public static class PolicedHandler { public static void Handle(Policed command) { } }
            [Middleware(typeof(PlainAudit))]
            public static class UnwrappedHandler { public static void Handle(Unwrapped command) { } }
            [Middleware(typeof(ScopedAudit))]
            public static class ScopedHandler { public static void Handle(Scoped command) { } }
            [Middleware(typeof(IgnoredAudit))]
            public static class IgnoredHandler { public static void Handle(Ignored command) { } }
            public static class OwnHandler
            {
                public static OutgoingMessages Before(Own command) => [new FromHandlerType()];
                public static void Finally() { }
                public static void Handle(Own command) { }
            }
            public static class Endpoint
            {
                public static OutgoingMessages Before(Request request) => [new FromEndpointType()];
                public static void Finally() { }
                [Wolverine.Http.WolverinePost("/requests")]
                public static void Post(Request request) { }
            }
            public static class Configuration
            {
                public static void Configure(WolverineOptions options, Wolverine.Http.WolverineHttpOptions http)
                {
                    options.Policies.AddMiddleware(typeof(PolicyAudit));
                    options.Policies.ForMessagesOfType<Typed>().AddMiddleware<TypedAudit>();
                    http.AddMiddleware(typeof(HttpPolicyAudit));
                }
            }
        }
        """;

    static string ChainOf(RelationshipFact fact) => new[] { "AttributedHandler", "TypedHandler", "InheritedHandler", "PolicedHandler", "UnwrappedHandler", "ScopedHandler", "IgnoredHandler", "OwnHandler", "Request" }
        .FirstOrDefault(_ => fact.Definition.Key.Source.Value.Contains(_, StringComparison.Ordinal)) ?? fact.Definition.Key.Source.Value;

    static readonly string[] _sent =
    [
        "IgnoredHandler>FromIgnored",
        "OwnHandler>FromHandlerType",
        "Request>FromEndpointType",
        "ScopedHandler>FromScoped",
        "UnwrappedHandler>FromPlain"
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
    [Fact] void should_cascade_only_what_wolverine_captures_from_the_combined_adapter() => Sent(_combined, RelationshipKind.Cascades).ShouldEqual(_sent);
    [Fact] void should_cascade_only_what_wolverine_captures_from_the_independent_adapter() => Sent(_independent, RelationshipKind.Cascades).ShouldEqual(_sent);

    [Fact]
    void should_report_unread_messages_only_where_wolverine_captures_them() => _combined.Diagnostics
        .Count(_ => _.Code == WolverineDiagnosticCodes.OutgoingMessagesUnresolved)
        .ShouldEqual(1);
}
