// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.CritterStack.Screenplay.for_FactParity.given;

namespace Cratis.CritterStack.Screenplay.for_WolverineMartenScreenplayAdapter;

public class when_selected_stages_have_no_authored_body : a_marten_aggregate_workflow
{
    const string Application = """
        public sealed record OpenAccount(System.Guid Id);
        public sealed record AccountOpened(System.Guid Id);
        public sealed record Account(System.Guid Id);

        [Wolverine.Marten.AggregateHandler]
        public partial class OpenAccountHandler
        {
            public static AccountOpened Handle(OpenAccount command, Account account) => new(command.Id);
        }
        """;

    const string ReferencedStageHandler = """
        namespace FactParity;
        public partial class OpenAccountHandler : StageBase;
        """;

    const string GeneratedStageHandler = """
        namespace FactParity;
        public partial class OpenAccountHandler { public static void Before() { } }
        """;

    DotNetProjectCompilation _withReferencedStage = null!;
    DotNetProjectCompilation _withGeneratedStage = null!;
    AdapterContribution _referencedResult = null!;
    AdapterContribution _generatedResult = null!;

    void Establish()
    {
        var project = AggregateProject(Application);
        var referencedAssembly = CSharpCompilation.Create(
            "ExternalStages",
            [CSharpSyntaxTree.ParseText("public abstract class StageBase { public void Before() { } }")],
            SharedPlatformReferences.All,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var image = new MemoryStream();
        referencedAssembly.Emit(image).Success.ShouldBeTrue();
        _withReferencedStage = project with
        {
            Compilation = project.Compilation.AddReferences(MetadataReference.CreateFromImage(image.ToArray()))
                .AddSyntaxTrees(CSharpSyntaxTree.ParseText(ReferencedStageHandler, path: "/workspace/FactParity/GeneratedBase.cs"))
        };
        _withGeneratedStage = project with
        {
            Compilation = project.Compilation.AddSyntaxTrees(CSharpSyntaxTree.ParseText(GeneratedStageHandler, path: "/workspace/FactParity/GeneratedStages.cs"))
        };
    }

    void Because()
    {
        var adapter = new WolverineMartenScreenplayAdapter();
        _referencedResult = adapter.Analyze(new([_withReferencedStage]), new());
        _generatedResult = adapter.Analyze(new([_withGeneratedStage]), new());
    }

    [Fact] void should_not_emit_facts_with_an_inherited_stage_from_another_assembly() => _referencedResult.Facts.ShouldBeEmpty();
    [Fact] void should_report_the_entry_point_with_an_inherited_stage_from_another_assembly() => _referencedResult.Diagnostics.Select(diagnostic => diagnostic.Code).ShouldEqual(["WOLVERINE0040"]);
    [Fact] void should_not_emit_facts_with_a_stage_from_generated_source() => _generatedResult.Facts.ShouldBeEmpty();
    [Fact] void should_report_the_entry_point_with_a_stage_from_generated_source() => _generatedResult.Diagnostics.Select(diagnostic => diagnostic.Code).ShouldEqual(["WOLVERINE0040"]);
}
