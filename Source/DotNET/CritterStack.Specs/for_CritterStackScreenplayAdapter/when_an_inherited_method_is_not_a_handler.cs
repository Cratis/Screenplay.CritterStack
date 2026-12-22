// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_CritterStackScreenplayAdapter;

public class when_an_inherited_method_is_not_a_handler : given.an_unread_consequence_application
{
    DotNetProjectCompilation _project = null!;
    AdapterContribution _result = null!;

    void Establish() => _project = CreateApplication(
        Case("Override", "public virtual void Handle(Change command) { }", "public override void Handle(Change command) { }"),
        Case("Hidden", "public void Handle(Change command) { }", "public new void Handle(Change command) { }"),
        Case("Static", "public static void Handle(Change command) { }"),
        Case("Ignored", "[Wolverine.WolverineIgnore] public void Handle(Change command) { }"),
        Case("IgnoredBase", "public void Handle(Change command) { }", baseAttribute: "[Wolverine.WolverineIgnore]"),
        Case("Primitive", "public int Handle(Change command) => 1;"),
        Case("Protected", "protected void Handle(Change command) { }"),
        Case("Unrelated", "public void Describe(Change command) { }"),
        Case("Disposed", "[Wolverine.Http.WolverinePost(\"/disposed\")] public void Dispose() { }"),
        Case("HiddenDispose", "[Wolverine.Http.WolverinePost(\"/hidden\")] public void Dispose() { }", "public new void Dispose() { }"),
        ("Unread/PrimitiveSaga.cs",
            """
            namespace Unread.PrimitiveSagaCase;
            public record Begin(System.Guid Id);
            public record Change(System.Guid Id);
            public abstract class CountingSaga : Wolverine.Saga
            {
                public System.Guid Id { get; set; }

                public int Handle(Change command) => 1;
            }
            public class ChangeSaga : CountingSaga
            {
                public static ChangeSaga Start(Begin command) => new() { Id = command.Id };
            }
            """),
        ("Unread/OverriddenIgnore.cs",
            """
            namespace Unread.OverriddenIgnoreCase;
            public record Change(System.Guid Id);
            public abstract class RootBase
            {
                [Wolverine.WolverineIgnore]
                public virtual void Handle(Change command) { }
            }
            public abstract class ChangeBase : RootBase
            {
                public override void Handle(Change command) { }
            }
            public class ChangeHandler : ChangeBase;
            """),
        ("Unread/ExplicitEndpoint.cs",
            """
            namespace Unread.ExplicitEndpointCase;
            public record Change(System.Guid Id);
            [Wolverine.WolverineIgnore]
            public abstract class ChangeBase
            {
                [Wolverine.Http.WolverinePost("/change")]
                public void Post(Change command) { }
            }
            public class Changes : ChangeBase;
            public static class Configuration
            {
                public static void Configure(Wolverine.Configuration.HandlerDiscovery discovery) => discovery.IncludeType<Changes>();
            }
            """),
        ("Unread/Framework.Base.cs",
            """
            namespace Marten.Testing
            {
                public abstract class FrameworkBase
                {
                    public void Handle(Unread.FrameworkCase.Change command) { }
                }
            }
            namespace Unread.FrameworkCase
            {
                public record Change(System.Guid Id);
                public class ChangeHandler : Marten.Testing.FrameworkBase;
            }
            """));

    void Because() => _result = new CritterStackScreenplayAdapter().Analyze(new([_project]), new());

    [Fact] void should_compile_the_input() => _project.Compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();
    [Fact] void should_not_report_an_inherited_handler() => _result.Diagnostics.Where(diagnostic => diagnostic.Code == WolverineDiagnosticCodes.InheritedHandlerOmitted).Select(diagnostic => diagnostic.Source?.Path).ShouldBeEmpty();

    static (string Path, string Source) Case(string name, string baseMember, string derivedMember = "", string baseAttribute = "") => (
        $"Unread/{name}.cs",
        $$"""
        namespace Unread.{{name}}Case;
        public record Change(System.Guid Id);
        {{baseAttribute}}
        public abstract class ChangeBase
        {
            {{baseMember}}
        }
        public class ChangeHandler : ChangeBase
        {
            {{derivedMember}}
        }
        """);
}
