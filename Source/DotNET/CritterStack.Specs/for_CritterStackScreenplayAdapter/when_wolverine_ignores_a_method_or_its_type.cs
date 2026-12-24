// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_CritterStackScreenplayAdapter;

public class when_wolverine_ignores_a_method_or_its_type : given.an_unread_consequence_application
{
    const string Handler = "public Changed Handle(Change command) => new(command.Id);";
    const string Stage = "public Wolverine.OutgoingMessages Before(Change command) => [new Changed(command.Id)]; public void Handle(Change command) { }";
    const string OverriddenHandler = "public override Changed Handle(Change command) => new(command.Id);";
    const string OverriddenStage = "public override Wolverine.OutgoingMessages Before(Change command) => [new Changed(command.Id)]; public void Handle(Change command) { }";
    const string SagaMember = "public abstract Changed Handle(Continue command);";
    const string Role = "public static ChangeSaga Start(Change command) => new() { Id = command.Id };";

    DotNetProjectCompilation _project = null!;
    AdapterContribution _result = null!;

    void Establish() => _project = CreateApplication(
        Case("Handler", "", "", Handler),
        Case("Stage", "", "", Stage),
        Case("OverriddenHandler", "", "public abstract Changed Handle(Change command);", OverriddenHandler),
        Case("OverriddenStage", "", "public abstract Wolverine.OutgoingMessages Before(Change command);", OverriddenStage),
        Case("IgnoredHandler", "", "[Wolverine.WolverineIgnore] public abstract Changed Handle(Change command);", OverriddenHandler),
        Case("IgnoredOverriddenStage", "", "[Wolverine.WolverineIgnore] public abstract Wolverine.OutgoingMessages Before(Change command);", OverriddenStage),
        Case("DerivedIgnore", "", "[Skip] public abstract Wolverine.OutgoingMessages Before(Change command);", OverriddenStage),
        Case("NotInheritedIgnore", "[SkipHere]", "[SkipHere] public abstract Wolverine.OutgoingMessages Before(Change command);", OverriddenStage),
        Case("IgnoredStage", "", "", $"[Wolverine.WolverineIgnore] {Stage}"),
        Case("IgnoredBase", "[Wolverine.WolverineIgnore]", "", Handler),
        Case("ExplicitIgnoredBase", "[Wolverine.WolverineIgnore]", "", Handler, "Changes"),
        SagaCase("Saga", ""),
        SagaCase("IgnoredSagaRole", "[Wolverine.WolverineIgnore] "),
        SagaCase("IgnoredSaga", "", sagaAttribute: "[Wolverine.WolverineIgnore]"),
        SagaCase("ExplicitIgnoredSaga", "", sagaAttribute: "[Wolverine.WolverineIgnore]"),
        SagaCase("GeneratedSagaRole", "", member: ""),
        GeneratedSagaMember("GeneratedSagaRole", ""),
        SagaCase("GeneratedIgnoredSagaRole", "", member: ""),
        GeneratedSagaMember("GeneratedIgnoredSagaRole", "[Wolverine.WolverineIgnore] "),
        SagaCase("IgnoredSagaBase", "", "[Wolverine.WolverineIgnore]"),
        ("Unread/Configuration.cs",
            """
            namespace Unread;
            public class SkipAttribute : Wolverine.WolverineIgnoreAttribute;
            [System.AttributeUsage(System.AttributeTargets.All, Inherited = false)]
            public class SkipHereAttribute : Wolverine.WolverineIgnoreAttribute;
            public static class Configuration
            {
                public static void Configure(Wolverine.Configuration.HandlerDiscovery discovery) => discovery
                    .IncludeType<ExplicitIgnoredBaseCase.Changes>()
                    .IncludeType<ExplicitIgnoredSagaCase.ChangeSaga>();
            }
            """));

    void Because() => _result = new CritterStackScreenplayAdapter().Analyze(new([_project]), new());

    [Fact] void should_compile_the_input() => _project.Compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();

    [Theory]
    [InlineData("Handler", true)]
    [InlineData("Stage", true)]
    [InlineData("OverriddenHandler", true)]
    [InlineData("OverriddenStage", true)]
    [InlineData("ExplicitIgnoredBase", true)]
    [InlineData("Saga", true)]
    [InlineData("ExplicitIgnoredSaga", true)]
    [InlineData("GeneratedSagaRole", true)]
    [InlineData("NotInheritedIgnore", true)]
    [InlineData("IgnoredHandler", false)]
    [InlineData("IgnoredStage", false)]
    [InlineData("IgnoredOverriddenStage", false)]
    [InlineData("IgnoredBase", false)]
    [InlineData("DerivedIgnore", false)]
    [InlineData("IgnoredSaga", false)]
    [InlineData("IgnoredSagaRole", false)]
    [InlineData("GeneratedIgnoredSagaRole", false)]
    [InlineData("IgnoredSagaBase", false)]
    void should_read_only_what_runs(string name, bool read) =>
        _result.Facts.OfType<RelationshipFact>()
            .Any(fact => fact.Definition.Key.Kind == RelationshipKind.Cascades &&
                fact.Definition.Key.Target.Value.EndsWith($"Unread.{name}Case.Changed", StringComparison.Ordinal))
            .ShouldEqual(read);

    static (string Path, string Source) Case(string name, string baseAttribute, string baseMember, string members, string type = "ChangeHandler") => (
        $"Unread/{name}.cs",
        $$"""
        namespace Unread.{{name}}Case;
        public record Change(System.Guid Id);
        public record Changed(System.Guid Id);
        {{baseAttribute}}
        public abstract class ChangeBase
        {
            {{baseMember}}
        }
        public class {{type}} : ChangeBase
        {
            {{members}}
        }
        """);

    static (string Path, string Source) SagaCase(string name, string memberAttribute, string baseAttribute = "", string member = SagaMember, string sagaAttribute = "") => (
        $"Unread/{name}.cs",
        $$"""
        namespace Unread.{{name}}Case;
        public record Change(System.Guid Id);
        public record Continue(System.Guid Id);
        public record Changed(System.Guid Id);
        {{baseAttribute}}
        public abstract partial class ChangeBase : Wolverine.Saga
        {
            public System.Guid Id { get; set; }

            {{memberAttribute}}{{member}}
        }
        {{sagaAttribute}}
        public class ChangeSaga : ChangeBase
        {
            {{Role}}

            public override Changed Handle(Continue command) => new(command.Id);
        }
        """);

    static (string Path, string Source) GeneratedSagaMember(string name, string attribute) => (
        $"Unread/{name}.g.cs",
        $$"""
        namespace Unread.{{name}}Case;
        public abstract partial class ChangeBase
        {
            {{attribute}}{{SagaMember}}
        }
        """);
}
