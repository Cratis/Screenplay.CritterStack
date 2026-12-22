// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_WolverineScreenplayAdapter;

public class when_the_selected_host_uses_wolverine : given.an_atomic_adapter_probe_context
{
    const string HostSource = """
        namespace App
        {
            public static class Host
            {
                public static void Start() => Wolverine.HostBuilder.UseWolverine();
            }
        }
        """;

    const string WolverineSurface = """
        namespace Wolverine
        {
            public sealed class WolverineOptions;
            public static class HostBuilder { public static void UseWolverine() { } }
        }
        """;

    AdapterProbeResult _probe = null!;
    GeneratedScreenplayDefinition _definition = null!;

    void Because()
    {
        var library = CreateContext(when_probing_without_authored_wolverine_use.ConventionOnlyHandlers + "\n" + WolverineSurface).Projects.Single();
        var libraryCompilation = (CSharpCompilation)library.Compilation;
        var hostSource = CSharpSyntaxTree.ParseText(HostSource, path: "/checkout/Host/Program.cs");
        var hostCompilation = CSharpCompilation.Create(
            "Host",
            [hostSource],
            [.. libraryCompilation.References, libraryCompilation.ToMetadataReference()],
            libraryCompilation.Options);
        var host = new DotNetProjectCompilation
        {
            Name = "Host",
            Compilation = hostCompilation,
            AuthoredSyntaxTrees = new HashSet<SyntaxTree> { hostSource },
            SourceContext = DotNetSourcePaths.Create(
                "Host/Host",
                new() { DisplayRoot = DotNetSourceDisplayRoot.Workspace, CasePolicy = DotNetSourcePathCasePolicy.Ordinal },
                [new DotNetSourceDocument { SyntaxTree = hostSource, ProjectRelativePath = "Program.cs", WorkspaceRelativePath = "Host/Program.cs" }])
        };
        libraryCompilation.GetDiagnostics().Concat(hostCompilation.GetDiagnostics()).ShouldNotContain(_ => _.Severity == DiagnosticSeverity.Error);
        var adapter = new WolverineScreenplayAdapter();
        var projects = new[] { host, library };
        _probe = adapter.Probe(new(projects));
        _definition = new CritterStackScreenplayGenerator([adapter]).Generate(projects, new() { Domain = "App" });
    }

    [Fact] void should_admit_wolverine_with_the_host_selected() => _probe.ShouldBeOfExactType<AdapterProbeApplicable>();
    [Fact] void should_generate_successfully() => _definition.IsSuccess.ShouldBeTrue();
    [Fact] void should_emit_the_library_handlers_cascade() => _definition.Graph.Relationships.ShouldContain(_ => _.Key.Kind == RelationshipKind.Cascades && _.Key.Target.Value.EndsWith("Pong", StringComparison.Ordinal));
}
