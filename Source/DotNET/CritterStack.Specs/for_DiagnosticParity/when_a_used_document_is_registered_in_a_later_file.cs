// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_DiagnosticParity;

/// <summary>
/// A document used in a handler file and registered through configuration in a later file keeps its document warnings at the
/// first use, as the canonical HelpDesk diagnostics do, in the combined adapter and in the native Marten adapter alike.
/// </summary>
public class when_a_used_document_is_registered_in_a_later_file : Specification
{
    const string FrameworkSource =
        """
        namespace Marten
        {
            public class StoreOptions
            {
                public MartenRegistry Schema { get; } = new();
                public void RegisterDocumentType<T>() { }
            }
            public class MartenRegistry
            {
                public DocumentMappingExpression<T> For<T>() => new();

                public class DocumentMappingExpression<T>;
            }
            public interface IDocumentSession
            {
                void Store<T>(T document);
            }
        }
        """;

    const string HandlerSource =
        """
        namespace Helpdesk;
        public class Customer { public System.Guid Id { get; set; } }
        public class Agent { public System.Guid Id { get; set; } }
        public static class LogIncidentEndpoint
        {
            public static void Post(Marten.IDocumentSession session)
            {
                session.Store(new Customer());
                session.Store(new Agent());
            }
        }
        """;

    const string ConfigurationSource =
        """
        namespace Helpdesk;
        public static class Program
        {
            public static void Configure(Marten.StoreOptions options)
            {
                options.Schema.For<Customer>();
                options.RegisterDocumentType<Agent>();
            }
        }
        """;

    static readonly MetadataReference[] _references =
    [
        .. ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES"))
            .Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path))
    ];

    GeneratedScreenplayDefinition _combined = null!;
    GeneratedScreenplayDefinition _native = null!;

    void Because()
    {
        SyntaxTree[] trees =
        [
            CSharpSyntaxTree.ParseText(FrameworkSource, path: "/workspace/Helpdesk.Api/Framework.cs"),
            CSharpSyntaxTree.ParseText(HandlerSource, path: "/workspace/Helpdesk.Api/LogIncident.cs"),
            CSharpSyntaxTree.ParseText(ConfigurationSource, path: "/workspace/Helpdesk.Api/Program.cs")
        ];
        var compilation = CSharpCompilation.Create("Helpdesk.Api", trees, _references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        compilation.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();
        var project = new DotNetProjectCompilation
        {
            Name = "Helpdesk.Api",
            ProjectPath = "/workspace/Helpdesk.Api/Helpdesk.Api.csproj",
            SourceRoot = "/workspace",
            Compilation = compilation,
            AuthoredSyntaxTrees = trees.ToHashSet(),
            SourceContext = DotNetSourcePaths.Create(
                "Helpdesk.Api/Helpdesk.Api",
                new DotNetSourcePathPolicy { DisplayRoot = DotNetSourceDisplayRoot.Workspace, CasePolicy = DotNetSourcePathCasePolicy.Ordinal },
                [.. trees.Select(tree => new DotNetSourceDocument
                {
                    SyntaxTree = tree,
                    ProjectRelativePath = Path.GetRelativePath("/workspace/Helpdesk.Api", tree.FilePath),
                    WorkspaceRelativePath = Path.GetRelativePath("/workspace", tree.FilePath)
                })])
        };
        var options = new CritterStackScreenplayOptions { Domain = "Helpdesk" };
        _combined = new CritterStackScreenplayGenerator().Generate([project], options);
        _native = new CritterStackScreenplayGenerator([new MartenScreenplayAdapter()]).Generate([project], options);
    }

    static SourceRange? Located(GeneratedScreenplayDefinition result, string code, string document) =>
        result.Diagnostics.Single(diagnostic => string.Equals(diagnostic.Code, code, StringComparison.Ordinal) && diagnostic.Message.Contains($"'{document}'", StringComparison.Ordinal)).Source;

    [Theory]
    [InlineData("GEN0004", "Customer")]
    [InlineData("MARTEN0003", "Customer")]
    [InlineData("GEN0004", "Agent")]
    [InlineData("MARTEN0003", "Agent")]
    void should_locate_the_combined_warning_at_the_first_use(string code, string document) => Path.GetFileName(Located(_combined, code, document)!.Path).ShouldEqual("LogIncident.cs");

    [Theory]
    [InlineData("GEN0004", "Customer")]
    [InlineData("MARTEN0003", "Customer")]
    [InlineData("GEN0004", "Agent")]
    [InlineData("MARTEN0003", "Agent")]
    void should_locate_the_native_warning_where_the_combined_adapter_does(string code, string document) => Located(_native, code, document).ShouldEqual(Located(_combined, code, document));
}
