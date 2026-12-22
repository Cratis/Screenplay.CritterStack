// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_CritterStackScreenplayAdapter;

public class when_inherited_methods_are_reported : given.an_unread_consequence_application
{
    const string Method = "public void Handle(PlaceOrder command) { }";

    const string Application =
        """
        namespace Unread.Placing;
        public record PlaceOrder(System.Guid Id);
        public record CancelOrder(System.Guid Id);
        public abstract class PlacingBase
        {
            public void Handle(PlaceOrder command) { }
        }
        public class PlaceOrderHandler : PlacingBase
        {
            public void Handle(CancelOrder command) { }
        }
        """;

    DotNetProjectCompilation _project = null!;
    DotNetProjectCompilation _withoutTheMethod = null!;
    AdapterContribution _result = null!;
    AdapterContribution _baseline = null!;
    string _screenplay = null!;
    string _baselineScreenplay = null!;

    void Establish()
    {
        _project = CreateApplication(("Unread/Placing.cs", Application));

        // Blanks keep every source position, so only the inherited method differs.
        _withoutTheMethod = CreateApplication(("Unread/Placing.cs", Application.Replace(Method, new string(' ', Method.Length), StringComparison.Ordinal)));
    }

    void Because()
    {
        _result = new CritterStackScreenplayAdapter().Analyze(new([_project]), new());
        _baseline = new CritterStackScreenplayAdapter().Analyze(new([_withoutTheMethod]), new());
        _screenplay = new CritterStackScreenplayGenerator().Generate([_project], new CritterStackScreenplayOptions { Domain = "Inherited" }).Source;
        _baselineScreenplay = new CritterStackScreenplayGenerator().Generate([_withoutTheMethod], new CritterStackScreenplayOptions { Domain = "Inherited" }).Source;
    }

    [Fact] void should_compile_the_input() => _project.Compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();
    [Fact] void should_report_the_inherited_method() => _result.Diagnostics.Count(diagnostic => diagnostic.Code == WolverineDiagnosticCodes.InheritedHandlerOmitted).ShouldEqual(1);
    [Fact] void should_keep_the_facts() => Facts(_result).ShouldEqual(Facts(_baseline));
    [Fact] void should_keep_the_screenplay() => _screenplay.ShouldEqual(_baselineScreenplay);

    static string Facts(AdapterContribution contribution) =>
        string.Join('\n', contribution.Facts.Select(fact => System.Text.Json.JsonSerializer.Serialize(fact, fact.GetType())));
}
