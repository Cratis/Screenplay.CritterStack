// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_CritterStackScreenplayAdapter;

public class when_a_compound_stage_writes_to_the_event_store : given.an_unread_consequence_application
{
    const string Archive = "session.Events.ArchiveStream(command.Id);";
    const string Purge = "session.HardDelete(command);";

    static readonly (string Path, string Source)[] _files =
    [
        Handler("Before", "public static void Before(Change command, Marten.IDocumentSession session)", Archive),
        Handler("Load", "public static State Load(Change command, Marten.IDocumentSession session)", Archive, "return new State();", ", State state"),
        Handler("Validate", "public static System.Collections.Generic.IEnumerable<string> Validate(Change command, Marten.IDocumentSession session)", Archive, "return [];"),
        Handler("After", "public static void After(Change command, Marten.IDocumentSession session)", Archive),
        Handler("AfterCommit", "public static void AfterCommit(Change command, Marten.IDocumentSession session)", Archive),
        Handler("Finally", "public static void Finally(Change command, Marten.IDocumentSession session)", Archive),
        Handler("OnException", "public static void OnException(System.InvalidOperationException exception, Change command, Marten.IDocumentSession session)", Archive),
        Handler("HardDelete", "public static void Before(Change command, Marten.IDocumentSession session)", Purge),
        ("Unread/Endpoint.cs",
            $$"""
            namespace Unread.EndpointCase;
            public record ChangeInvoice(System.Guid Id);
            public static class ChangeInvoiceEndpoint
            {
                public static void Before(ChangeInvoice command, Marten.IDocumentSession session)
                {
                    {{Archive}}
                }

                [Wolverine.Http.WolverinePost("/invoices/change")]
                public static void Post(ChangeInvoice command) { }
            }
            """),
        ("Unread/Middleware.cs",
            $$"""
            namespace Unread.MiddlewareCase;
            public record Change(System.Guid Id);
            public static class AuditMiddleware
            {
                public static void Before(Change command, Marten.IDocumentSession session)
                {
                    {{Archive}}
                }
            }
            [Wolverine.Attributes.Middleware(typeof(AuditMiddleware))]
            public static class ChangeHandler
            {
                public static void Handle(Change command) { }
            }
            """)
    ];

    DotNetProjectCompilation _project = null!;
    DotNetProjectCompilation _withoutWrites = null!;
    AdapterContribution _result = null!;
    AdapterContribution _baseline = null!;
    AdapterContribution _independent = null!;
    string _screenplay = null!;
    string _baselineScreenplay = null!;

    void Establish()
    {
        _project = CreateApplication(_files);

        // Blanks keep every source position, so only the writes differ.
        _withoutWrites = CreateApplication([.. _files.Select(file => (file.Path, file.Source
            .Replace(Archive, new string(' ', Archive.Length), StringComparison.Ordinal)
            .Replace(Purge, new string(' ', Purge.Length), StringComparison.Ordinal)))]);
    }

    void Because()
    {
        _result = new CritterStackScreenplayAdapter().Analyze(new([_project]), new());
        _baseline = new CritterStackScreenplayAdapter().Analyze(new([_withoutWrites]), new());
        _independent = new WolverineScreenplayAdapter().Analyze(new([_project]), new());
        _screenplay = new CritterStackScreenplayGenerator().Generate([_project], new CritterStackScreenplayOptions { Domain = "Stages" }).Source;
        _baselineScreenplay = new CritterStackScreenplayGenerator().Generate([_withoutWrites], new CritterStackScreenplayOptions { Domain = "Stages" }).Source;
    }

    [Fact] void should_compile_the_input() => _project.Compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();

    [Theory]
    [InlineData("Before", "WOLVERINE0035")]
    [InlineData("Load", "WOLVERINE0035")]
    [InlineData("Validate", "WOLVERINE0035")]
    [InlineData("After", "WOLVERINE0035")]
    [InlineData("AfterCommit", "WOLVERINE0035")]
    [InlineData("Finally", "WOLVERINE0035")]
    [InlineData("OnException", "WOLVERINE0035")]
    [InlineData("HardDelete", "WOLVERINE0038")]
    [InlineData("Endpoint", "WOLVERINE0035")]
    [InlineData("Middleware", "WOLVERINE0035")]
    void should_report_the_write_once_at_the_call(string name, string code)
    {
        var diagnostics = _result.Diagnostics.Where(diagnostic => diagnostic.Code == code && diagnostic.Source?.Path == $"Unread/{name}.cs").ToArray();
        diagnostics.Length.ShouldEqual(1);
        diagnostics[0].Source!.StartLine.ShouldEqual(LineOfTheWrite(name));
    }

    [Fact] void should_keep_the_facts() => Facts(_result).ShouldEqual(Facts(_baseline));
    [Fact] void should_keep_the_screenplay() => _screenplay.ShouldEqual(_baselineScreenplay);
    [Fact] void should_keep_the_other_diagnostics() => OtherDiagnostics(_result).ShouldEqual(OtherDiagnostics(_baseline));
    [Fact] void should_not_change_the_independent_adapter() => _independent.Diagnostics.Where(diagnostic => diagnostic.Code is "WOLVERINE0035" or "WOLVERINE0036" or "WOLVERINE0037" or "WOLVERINE0038").ShouldBeEmpty();

    static int LineOfTheWrite(string name)
    {
        var lines = _files.Single(file => file.Path == $"Unread/{name}.cs").Source.Split('\n');
        return Array.FindIndex(lines, line => line.Contains(Archive, StringComparison.Ordinal) || line.Contains(Purge, StringComparison.Ordinal)) + 1;
    }

    static string Facts(AdapterContribution contribution) =>
        string.Join('\n', contribution.Facts.Select(fact => System.Text.Json.JsonSerializer.Serialize(fact, fact.GetType())));

    static string OtherDiagnostics(AdapterContribution contribution) =>
        string.Join('\n', contribution.Diagnostics
            .Where(diagnostic => diagnostic.Code is not "WOLVERINE0035" and not "WOLVERINE0038")
            .Select(diagnostic => $"{diagnostic.Code}|{diagnostic.Message}|{diagnostic.Source?.Path}|{diagnostic.Source?.StartLine}"));

    static (string Path, string Source) Handler(string name, string signature, string write, string result = "", string extraParameters = "") => (
        $"Unread/{name}.cs",
        $$"""
        namespace Unread.{{name}}Case;
        public record Change(System.Guid Id);
        public record State;
        public static class ChangeHandler
        {
            {{signature}}
            {
                {{write}}
                {{result}}
            }

            public static void Handle(Change command{{extraParameters}}) { }
        }
        """);
}
