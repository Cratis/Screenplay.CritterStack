// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.CritterStack.Screenplay.for_FactParity.given;

namespace Cratis.CritterStack.Screenplay.for_WolverineMartenScreenplayAdapter;

public class when_an_unmatched_stage_has_an_unproved_effect : a_marten_aggregate_workflow
{
    const string StageFramework = """
        namespace Wolverine
        {
            public enum HandlerContinuation { Continue, Stop }
            public class OutgoingMessages : System.Collections.Generic.List<object>;
            public interface IMessageContext : IMessageBus
            {
                System.Threading.Tasks.ValueTask RespondToSenderAsync(object response);
            }
            public interface IPolicies
            {
                void AddMiddleware<T>(System.Func<object, bool>? filter = null);
                MessageTypePolicies<T> ForMessagesOfType<T>();
            }
            public class MessageTypePolicies<T>
            {
                public MessageTypePolicies<T> AddMiddleware<TMiddleware>() => this;
            }
            public sealed partial class WolverineOptions { public IPolicies Policies => null!; }
        }
        namespace Wolverine.Runtime
        {
            public class MessageBus : Wolverine.IMessageBus
            {
                public System.Threading.Tasks.ValueTask PublishAsync<T>(T message) => default;
                public System.Threading.Tasks.ValueTask SendAsync<T>(T message, Wolverine.DeliveryOptions? options = null) => default;
            }
            public class MessageContext : MessageBus, Wolverine.IMessageContext
            {
                public System.Threading.Tasks.ValueTask RespondToSenderAsync(object response) => default;
            }
        }
        namespace Wolverine.Marten.Requirements { public interface IMartenDataRequirement; }
        namespace Wolverine.Attributes
        {
            public abstract class ScopedMiddlewareAttribute : System.Attribute;
            public class WolverineOnExceptionAttribute : ScopedMiddlewareAttribute;
            public class MiddlewareAttribute(params System.Type[] middlewareTypes) : System.Attribute;
        }
        """;

    const string Archive = "session.Events.ArchiveStream(System.Guid.Empty);";

    const string AuthoredAudit = "public sealed class Audit { public static void Before() { } }";

    const string ArchivingAudit = "public sealed class Audit { public static void Before(OpenAccount command, Marten.IDocumentSession session) => " + Archive + " }";

    const string DerivedAttribute = "public sealed class AuditedAttribute : Wolverine.Attributes.MiddlewareAttribute { public AuditedAttribute() : base(typeof(Audit)) { } }";

    static readonly (string Scenario, string Stage, string HandlerBase, string ExtraTypes, string Attribute)[] _cases =
    [
        ("session-only validation", $"public static void Validate(Marten.IDocumentSession session) => {Archive}", "", "", ""),
        ("session-first before stage", $"public static void Before(Marten.IDocumentSession session, OpenAccount command) => {Archive}", "", "", ""),
        ("exception stage without message", $"public static void OnException(System.Exception exception, Marten.IDocumentSession session) => {Archive}", "", "", ""),
        ("inherited instance stage", "", ": StageBase", $"public abstract class StageBase {{ public void Before(Marten.IDocumentSession session) => {Archive} }}", ""),
        ("publication", "public static void Before(Wolverine.IMessageBus bus) => _ = bus.PublishAsync(new AccountAlert());", "", "public sealed record AccountAlert;", ""),
        ("handler continuation", "public static Wolverine.HandlerContinuation Validate(Marten.IDocumentSession session) => Wolverine.HandlerContinuation.Stop;", "", "", ""),
        ("validation messages", "public static string[] Validate(Marten.IDocumentSession session) => [\"invalid\"];", "", "", ""),
        ("middleware validation", "", "", $"public static class Audit {{ public static void Validate(Marten.IDocumentSession session) => {Archive} }}", "[Wolverine.Attributes.Middleware(typeof(Audit))]"),
        ("exception attribute on a renamed stage", $"[Wolverine.Attributes.WolverineOnException] public static void Recover(System.Exception exception, Marten.IDocumentSession session) => {Archive}", "", "", ""),
        ("returned outgoing messages", "public static Wolverine.OutgoingMessages Before() => [new AccountAlert()];", "", "public sealed record AccountAlert;", ""),
        ("publication through a message context", "public static void Before(Wolverine.Runtime.MessageContext context) => _ = context.PublishAsync(new AccountAlert());", "", "public sealed record AccountAlert;", ""),
        ("response to the sender", "public static void Before(Wolverine.IMessageContext context) => _ = context.RespondToSenderAsync(new AccountAlert());", "", "public sealed record AccountAlert;", ""),
        ("data requirement", "public static Wolverine.Marten.Requirements.IMartenDataRequirement Before() => null!;", "", "", ""),
        ("conditional middleware", "", "", $"{AuthoredAudit} public static class Setup {{ public static void Configure(Wolverine.WolverineOptions options, bool audit) {{ if (audit) options.Policies.AddMiddleware<Audit>(); }} }}", ""),
        ("filtered middleware", "", "", $"{AuthoredAudit} public static class Setup {{ public static void Configure(Wolverine.WolverineOptions options) => options.Policies.AddMiddleware<Audit>(_ => true); }}", ""),
        ("registered middleware from a referenced assembly", "", "", "public static class Setup { public static void Configure(Wolverine.WolverineOptions options) => options.Policies.AddMiddleware<External.Audit>(); }", ""),
        ("attributed middleware from a referenced assembly", "", "", "", "[Wolverine.Attributes.Middleware(typeof(External.Audit))]"),
        ("middleware for the message type", "", "", $"{ArchivingAudit} public static class Setup {{ public static void Configure(Wolverine.WolverineOptions options) => options.Policies.ForMessagesOfType<OpenAccount>().AddMiddleware<Audit>(); }}", ""),
        ("conditional middleware for the message type", "", "", $"{AuthoredAudit} public static class Setup {{ public static void Configure(Wolverine.WolverineOptions options, bool audit) {{ if (audit) options.Policies.ForMessagesOfType<OpenAccount>().AddMiddleware<Audit>(); }} }}", ""),
        ("unreadable middleware for a base message type", "", "", "public static class Setup { public static void Configure(Wolverine.WolverineOptions options) => options.Policies.ForMessagesOfType<object>().AddMiddleware<External.Audit>(); }", ""),
        ("attribute on a base class", "", ": StageBase", $"{ArchivingAudit} [Wolverine.Attributes.Middleware(typeof(Audit))] public abstract class StageBase;", ""),
        ("derived attribute", "", "", $"{ArchivingAudit} {DerivedAttribute}", "[Audited]"),
        ("derived attribute choosing types at runtime", "", "", $"{AuthoredAudit} public sealed class AuditedAttribute(params System.Type[] types) : Wolverine.Attributes.MiddlewareAttribute(types);", "[Audited(typeof(Audit))]"),
        ("derived attribute chaining to another constructor", "", "", $"{AuthoredAudit} public sealed class Other; public sealed class AuditedAttribute : Wolverine.Attributes.MiddlewareAttribute {{ public AuditedAttribute() : this(typeof(Audit)) {{ }} AuditedAttribute(System.Type type) : base(type, typeof(Other)) {{ }} }}", "[Audited]"),
        ("derived attribute with an unrelated enum argument", "", "", $"{AuthoredAudit} public enum Level {{ Min, Low, Max }} public sealed class AuditedAttribute(Level level) : Wolverine.Attributes.MiddlewareAttribute(typeof(Audit));", "[Audited(Level.Max)]"),
        ("middleware for an open message type", "", "", $"{AuthoredAudit} public static class Setup {{ public static void Configure<T>(Wolverine.WolverineOptions options) => options.Policies.ForMessagesOfType<T>().AddMiddleware<Audit>(); }}", "")
    ];

    (string Scenario, DotNetProjectCompilation Project)[] _projects = null!;
    (string Scenario, AdapterContribution Result)[] _results = null!;

    static string Application(string stage, string handlerBase, string extraTypes, string attribute) => $$"""
        public sealed record OpenAccount(System.Guid Id);
        public sealed record AccountOpened(System.Guid Id);
        public sealed record Account(System.Guid Id);

        {{extraTypes}}

        [Wolverine.Marten.AggregateHandler]
        {{attribute}}
        public class OpenAccountHandler {{handlerBase}}
        {
            {{stage}}
            public static AccountOpened Handle(OpenAccount command, Account account) => new(command.Id);
        }
        """;

    void Establish()
    {
        var external = ExternalMiddleware();
        _projects =
        [
            .. _cases.Select(item => (item.Scenario, AggregateProject(Application(item.Stage, item.HandlerBase, item.ExtraTypes, item.Attribute), StageFramework, external)))
        ];
    }

    void Because() => _results = [.. _projects.Select(item => (item.Scenario, new WolverineMartenScreenplayAdapter().Analyze(new([item.Project]), new())))];

    [Fact] void should_not_emit_partial_facts() => _results.Where(item => item.Result.Facts.Count > 0).Select(item => item.Scenario).ShouldBeEmpty();
    [Fact] void should_report_each_unproved_entry_point() => _results.Where(item =>
        !item.Result.Diagnostics.Select(diagnostic => diagnostic.Code).SequenceEqual(["WOLVERINE0040"])).Select(item => item.Scenario).ShouldBeEmpty();
}
