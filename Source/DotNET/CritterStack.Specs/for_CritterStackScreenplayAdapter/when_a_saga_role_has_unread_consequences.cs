// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_CritterStackScreenplayAdapter;

public class when_a_saga_role_has_unread_consequences : given.an_unread_consequence_application
{
    const string Archive = "session.Events.ArchiveStream(command.Id);";
    const string Purge = "session.HardDelete(command);";

    const string Application =
        """
        namespace Unread.Shipping;
        public record BeginShipping(System.Guid Id);
        public record ProceedShipping(System.Guid Id);
        public record Shipped(System.Guid Id);
        public class Audit : Wolverine.ISideEffect;
        public class ShippingSaga : Wolverine.Saga
        {
            public System.Guid Id { get; set; }

            public static (ShippingSaga, Wolverine.OutgoingMessages, Audit) Start(BeginShipping command, Marten.IDocumentSession session)
            {
                session.Events.ArchiveStream(command.Id);
                session.HardDelete(command);
                var messages = new Wolverine.OutgoingMessages();
                messages.Add(new Shipped(command.Id));
                return (new ShippingSaga { Id = command.Id }, messages, new Audit());
            }

            public (Wolverine.OutgoingMessages, Audit) Handle(ProceedShipping command, Marten.IDocumentSession session)
            {
                session.Events.ArchiveStream(command.Id);
                session.HardDelete(command);
                var messages = new Wolverine.OutgoingMessages();
                messages.Add(new Shipped(command.Id));
                return (messages, new Audit());
            }
        }
        """;

    DotNetProjectCompilation _project = null!;
    DotNetProjectCompilation _withoutWrites = null!;
    AdapterContribution _result = null!;
    AdapterContribution _baseline = null!;
    AdapterContribution _independent = null!;
    string _screenplay = null!;
    string _baselineScreenplay = null!;

    void Establish()
    {
        _project = CreateApplication(("Unread/Shipping.cs", Application));

        // Blanks keep every source position, so only the writes differ.
        _withoutWrites = CreateApplication(("Unread/Shipping.cs", Application
            .Replace(Archive, new string(' ', Archive.Length), StringComparison.Ordinal)
            .Replace(Purge, new string(' ', Purge.Length), StringComparison.Ordinal)));
    }

    void Because()
    {
        _result = new CritterStackScreenplayAdapter().Analyze(new([_project]), new());
        _baseline = new CritterStackScreenplayAdapter().Analyze(new([_withoutWrites]), new());
        _independent = new WolverineScreenplayAdapter().Analyze(new([_project]), new());
        _screenplay = new CritterStackScreenplayGenerator().Generate([_project], new CritterStackScreenplayOptions { Domain = "Sagas" }).Source;
        _baselineScreenplay = new CritterStackScreenplayGenerator().Generate([_withoutWrites], new CritterStackScreenplayOptions { Domain = "Sagas" }).Source;
    }

    [Fact] void should_compile_the_input() => _project.Compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();

    [Theory]
    [InlineData("Start", "WOLVERINE0035")]
    [InlineData("Start", "WOLVERINE0036")]
    [InlineData("Start", "WOLVERINE0037")]
    [InlineData("Start", "WOLVERINE0038")]
    [InlineData("Handle", "WOLVERINE0035")]
    [InlineData("Handle", "WOLVERINE0036")]
    [InlineData("Handle", "WOLVERINE0037")]
    [InlineData("Handle", "WOLVERINE0038")]
    void should_report_each_consequence_once_for_the_role(string role, string code) =>
        _result.Diagnostics.Count(diagnostic => diagnostic.Code == code && diagnostic.Message.Contains($"'ShippingSaga.{role}'", StringComparison.Ordinal)).ShouldEqual(1);

    [Fact] void should_keep_the_facts() => Facts(_result).ShouldEqual(Facts(_baseline));
    [Fact] void should_keep_the_screenplay() => _screenplay.ShouldEqual(_baselineScreenplay);
    [Fact] void should_not_change_the_independent_adapter() => _independent.Diagnostics.Where(diagnostic => diagnostic.Code is "WOLVERINE0035" or "WOLVERINE0036" or "WOLVERINE0037" or "WOLVERINE0038").ShouldBeEmpty();

    static string Facts(AdapterContribution contribution) =>
        string.Join('\n', contribution.Facts.Select(fact => System.Text.Json.JsonSerializer.Serialize(fact, fact.GetType())));
}
