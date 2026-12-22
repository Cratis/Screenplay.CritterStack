// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_CritterStackScreenplayAdapter;

public class when_projects_sharing_an_assembly_identity_inherit_handlers : given.an_unread_consequence_application
{
    const string Inherited =
        """
        namespace Unread.Placing;
        public record PlaceOrder(System.Guid Id);
        public abstract class PlacingBase
        {
            public void Handle(PlaceOrder command) { }
        }
        public class PlaceOrderHandler : PlacingBase;
        """;

    AdapterContribution _result = null!;

    void Because() => _result = new CritterStackScreenplayAdapter().Analyze(new([Application("First"), Application("Second")]), new());

    [Fact] void should_report_the_handler_of_each_project() => _result.Diagnostics.Count(diagnostic => diagnostic.Code == WolverineDiagnosticCodes.InheritedHandlerOmitted).ShouldEqual(2);
    [Fact] void should_not_report_an_ambiguous_handler() => _result.Diagnostics.Where(diagnostic => diagnostic.Severity == GenerationDiagnosticSeverity.Error).Select(diagnostic => diagnostic.Message).ShouldBeEmpty();

    [Theory]
    [InlineData("First")]
    [InlineData("Second")]
    void should_keep_the_other_artifacts(string project) => _result.Facts.OfType<ArtifactFact>().Any(fact => fact.Definition.Name == $"Change{project}").ShouldBeTrue();

    static DotNetProjectCompilation Application(string name)
    {
        var application = CreateApplication(
            ("Unread/Inherited.cs", Inherited),
            ($"Unread/{name}.cs",
                $$"""
                namespace Unread.{{name}};
                public record Change{{name}}(System.Guid Id);
                public static class Change{{name}}Handler
                {
                    public static void Handle(Change{{name}} command) { }
                }
                """));
        return application with
        {
            Name = name,
            ProjectPath = $"/workspace/{name}/{name}.csproj",
            SourceContext = DotNetSourcePaths.Create(
                $"{name}/{name}",
                new DotNetSourcePathPolicy
                {
                    DisplayRoot = DotNetSourceDisplayRoot.Workspace,
                    CasePolicy = DotNetSourcePathCasePolicy.Ordinal
                },
                [
                    .. application.Compilation.SyntaxTrees.Select(tree => new DotNetSourceDocument
                    {
                        SyntaxTree = tree,
                        ProjectRelativePath = Path.GetFileName(tree.FilePath),
                        WorkspaceRelativePath = $"{name}/{Path.GetFileName(tree.FilePath)}"
                    })
                ])
        };
    }
}
