// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_CritterStackScreenplayAdapter;

public class when_inheriting_attribute_middleware : given.a_wolverine_attribute_middleware_application
{
    const string Source =
        """
        using Wolverine.Attributes;
        namespace InheritedMiddleware;
        public record FromBase;
        public record FromDerivedAttribute;
        public record FromOverride;
        public record Unreadable;
        public record Replaced;
        public record ShadowedNotice;
        public static class ShadowedAudit { public static Wolverine.OutgoingMessages Before() => [new ShadowedNotice()]; }
        [System.AttributeUsage(System.AttributeTargets.Class)]
        public class SingleAttribute() : MiddlewareAttribute(typeof(ShadowedAudit));
        [Single]
        public abstract class ShadowedBase;
        [Single(Scoping = MiddlewareScoping.HttpEndpoints)]
        public class ReplacedHandler : ShadowedBase { public static void Handle(Replaced message) { } }
        public record Ignored;
        public record BaseNotice;
        public record DerivedNotice;
        public record OverrideNotice;
        public record IgnoredNotice;
        public static class BaseAudit { public static Wolverine.OutgoingMessages Before() => [new BaseNotice()]; }
        public static class DerivedAudit { public static Wolverine.OutgoingMessages Before() => [new DerivedNotice()]; }
        public static class OverrideAudit { public static Wolverine.OutgoingMessages Before() => [new OverrideNotice()]; }
        public static class IgnoredAudit { public static Wolverine.OutgoingMessages Before() => [new IgnoredNotice()]; }

        public class AuditedAttribute() : MiddlewareAttribute(typeof(DerivedAudit));
        public class ChosenAttribute : MiddlewareAttribute
        {
            public ChosenAttribute() : base(System.Type.GetType("Chosen")!) { }
        }
        [System.AttributeUsage(System.AttributeTargets.Class, Inherited = false)]
        public class LocalAttribute() : MiddlewareAttribute(typeof(IgnoredAudit));

        [Middleware(typeof(BaseAudit))]
        public abstract class AuditedBase;
        public class FromBaseHandler : AuditedBase { public static void Handle(FromBase message) { } }

        public static class FromDerivedAttributeHandler
        {
            [Audited]
            public static void Handle(FromDerivedAttribute message) { }
        }

        public abstract class VirtualBase
        {
            [Middleware(typeof(OverrideAudit))]
            public virtual void Handle(FromOverride message) { }
        }
        public class FromOverrideHandler : VirtualBase { public override void Handle(FromOverride message) { } }

        [Chosen]
        public static class UnreadableHandler { public static void Handle(Unreadable message) { } }

        [Local]
        public abstract class LocalBase;
        public interface IMarked;
        public class IgnoredHandler : LocalBase, IMarked { public static void Handle(Ignored message) { } }
        """;

    DotNetProjectCompilation _project = null!;
    AdapterContribution _result = null!;

    void Establish() => _project = CreateProject(Source);

    void Because() => _result = Analyze(_project);

    [Fact] void should_compile() => _project.Compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(_ => _.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();

    [Fact]
    void should_apply_the_middleware_wolverine_would_read() => _result.Facts.OfType<RelationshipFact>()
        .Where(_ => _.Definition.Key.Kind == RelationshipKind.Cascades)
        .Select(_ => _.Definition.Key.Target.Value.Split('.')[^1])
        .Distinct()
        .ShouldContainOnly("BaseNotice", "DerivedNotice", "OverrideNotice");

    [Fact] void should_report_the_unreadable_attribute_once() => _result.Diagnostics.Count(_ => _.Code == "WOLVERINE0007").ShouldEqual(1);
}
