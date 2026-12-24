// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_CritterStackScreenplayAdapter;

public class when_registering_message_type_middleware : given.a_wolverine_attribute_middleware_application
{
    const string Source =
        """
        namespace TypedMiddleware;
        public interface IAudited;
        public record Command;
        public record Special : Command;
        public record Marked : IAudited;
        public record Other;
        public record CommandNotice;
        public record MarkedNotice;
        public record NeverNotice;
        public record Enveloped;
        public record EnvelopedNotice;
        [Wolverine.Attributes.WolverineMessageWrapper] public class Wrapper<T>;
        public static class WrappedHandler { public static void Handle(Wrapper<Enveloped> message) { } }
        public static class EnvelopedAudit { public static EnvelopedNotice Before(Enveloped message) => new(); }
        public sealed class UnmatchedBeforeAudit
        {
            public static void Before(Marked message) { }
            public static NeverNotice Finally(Command message) => new();
        }
        public static class SpecialHandler { public static void Handle(Special message) { } }
        public static class MarkedHandler { public static void Handle(Marked message) { } }
        public static class OtherHandler { public static void Handle(Other message) { } }
        public static class CommandAudit { public static CommandNotice Before(Command message) => new(); }
        public sealed class MarkedAudit
        {
            public static MarkedNotice Before(IAudited message) => new();
            public static NeverNotice After() => new();
        }
        public static class Configuration
        {
            public static void Configure(Wolverine.WolverineOptions options)
            {
                options.Policies.ForMessagesOfType<Command>().AddMiddleware(typeof(CommandAudit));
                var audited = options.Policies.ForMessagesOfType<IAudited>();
                audited.AddMiddleware<MarkedAudit>();
                options.Policies.ForMessagesOfType<Enveloped>().AddMiddleware(typeof(EnvelopedAudit));
                options.Policies.ForMessagesOfType<Command>().AddMiddleware<UnmatchedBeforeAudit>();
            }
        }
        """;

    DotNetProjectCompilation _project = null!;
    AdapterContribution _result = null!;

    void Establish() => _project = CreateProject(Source);

    void Because() => _result = Analyze(_project);

    [Fact] void should_compile() => _project.Compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(_ => _.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();

    [Fact]
    void should_cascade_only_from_middleware_matching_each_message() => _result.Facts.OfType<RelationshipFact>()
        .Where(_ => _.Definition.Key.Kind == RelationshipKind.Cascades)
        .Select(_ => _.Definition.Key.Target.Value.Split('.')[^1])
        .Order(StringComparer.Ordinal)
        .ShouldContainOnly("CommandNotice", "EnvelopedNotice", "MarkedNotice");

    [Fact] void should_report_each_applied_stage_once() => _result.Diagnostics.Count(_ => _.Code == "WOLVERINE0020").ShouldEqual(3);
}
