// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_CritterStackScreenplayAdapter;

public class when_a_handler_inherits_its_method : given.an_unread_consequence_application
{
    const string Abstract =
        """
        namespace Unread.Placing;
        public record PlaceOrder(System.Guid Id);
        public abstract class PlacingBase
        {
            public void Handle(PlaceOrder command) { }
        }
        public class PlaceOrderHandler : PlacingBase;
        """;

    const string Concrete =
        """
        namespace Unread.Auditing;
        public record Audit(System.Guid Id);
        public class AuditHandler
        {
            public void Handle(Audit command) { }
        }
        public class DetailedAuditHandler : AuditHandler;
        """;

    const string Generic =
        """
        namespace Unread.Processing;
        public record ProcessOrder(System.Guid Id);
        public abstract class Processing<T>
        {
            public void Handle(T command) { }
        }
        public class ProcessOrderHandler : Processing<ProcessOrder>;
        """;

    const string Levels =
        """
        namespace Unread.Levels;
        public record Raise(System.Guid Id);
        public record Lower(System.Guid Id);
        public abstract class RootBase
        {
            public void Handle(Raise command) { }
        }
        public abstract class MiddleBase : RootBase
        {
            public void Consume(Lower command) { }
        }
        public class LevelHandler : MiddleBase;
        """;

    const string Endpoint =
        """
        namespace Unread.Importing;
        public record Import(System.Guid Id);
        public abstract class ImportBase
        {
            [Wolverine.Http.WolverinePost("/import")]
            public void Post(Import command) { }
        }
        public class ImportEndpoint : ImportBase;
        """;

    const string Hidden =
        """
        namespace Unread.Status;
        public class StatusBase
        {
            [Wolverine.Http.WolverinePost("/status")]
            public string Post() => "base";
        }
        public class StatusEndpoint : StatusBase
        {
            public new string Post() => "derived";
        }
        """;

    const string Explicit =
        """
        namespace Unread.Approving;
        public record Approve(System.Guid Id);
        [Wolverine.WolverineIgnore]
        public abstract class ApprovalBase
        {
            public void Handle(Approve command) { }
        }
        public class Approvals : ApprovalBase;
        public static class Configuration
        {
            public static void Configure(Wolverine.Configuration.HandlerDiscovery discovery) => discovery.IncludeType<Approvals>();
        }
        """;

    const string Saga =
        """
        namespace Unread.Renting;
        public record BeginRental(System.Guid Id);
        public record ExpireRental(System.Guid Id);
        public abstract class TimedSaga : Wolverine.Saga
        {
            public System.Guid Id { get; set; }

            public void Handle(ExpireRental command) { }
        }
        public class RentalSaga : TimedSaga
        {
            public static RentalSaga Start(BeginRental command) => new() { Id = command.Id };
        }
        """;

    DotNetProjectCompilation _project = null!;
    AdapterContribution _result = null!;
    AdapterContribution _independent = null!;

    void Establish() => _project = CreateApplication(
        ("Unread/Abstract.cs", Abstract),
        ("Unread/Concrete.cs", Concrete),
        ("Unread/Generic.cs", Generic),
        ("Unread/Levels.cs", Levels),
        ("Unread/Endpoint.cs", Endpoint),
        ("Unread/Hidden.cs", Hidden),
        ("Unread/Explicit.cs", Explicit),
        ("Unread/Saga.cs", Saga));

    void Because()
    {
        _result = new CritterStackScreenplayAdapter().Analyze(new([_project]), new());
        _independent = new WolverineScreenplayAdapter().Analyze(new([_project]), new());
    }

    [Fact] void should_compile_the_input() => _project.Compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();

    [Theory]
    [InlineData("Unread/Abstract.cs", "PlaceOrderHandler", "'Handle' from 'PlacingBase'", 7)]
    [InlineData("Unread/Concrete.cs", "DetailedAuditHandler", "'Handle' from 'AuditHandler'", 7)]
    [InlineData("Unread/Generic.cs", "ProcessOrderHandler", "'Handle' from 'Processing'", 7)]
    [InlineData("Unread/Levels.cs", "LevelHandler", "'Consume', 'Handle' from 'MiddleBase', 'RootBase'", 12)]
    [InlineData("Unread/Endpoint.cs", "ImportEndpoint", "'Post' from 'ImportBase'", 8)]
    [InlineData("Unread/Hidden.cs", "StatusEndpoint", "'Post' from 'StatusBase'", 7)]
    [InlineData("Unread/Explicit.cs", "Approvals", "'Handle' from 'ApprovalBase'", 8)]
    [InlineData("Unread/Saga.cs", "RentalSaga", "'Handle' from 'TimedSaga'", 10)]
    void should_report_the_derived_type_once(string path, string type, string inherited, int line)
    {
        var diagnostics = _result.Diagnostics.Where(diagnostic => diagnostic.Code == WolverineDiagnosticCodes.InheritedHandlerOmitted && diagnostic.Source?.Path == path).ToArray();
        diagnostics.Length.ShouldEqual(1);
        diagnostics[0].Message.ShouldContain($"'{type}' inherits {inherited}");
        diagnostics[0].Source!.StartLine.ShouldEqual(line);
    }

    [Fact] void should_not_change_the_independent_adapter() => _independent.Diagnostics.Where(diagnostic => diagnostic.Code == WolverineDiagnosticCodes.InheritedHandlerOmitted).ShouldBeEmpty();
}
