// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_CritterStackScreenplayAdapter;

public class when_unconsumed_loads_and_validations_return_outgoing_messages : given.a_wolverine_attribute_middleware_application
{
    const string Source =
        """
        namespace Unconsumed
        {
            using System.Threading.Tasks;
            using Wolverine;
            using Wolverine.Attributes;
            public record Command;
            public record Request;
            public record FromLoad;
            public record FromValidate;
            public record FromMiddlewareLoad;
            public record FromMiddlewareValidate;
            public record FromEndpointLoad;
            public record FromEndpointValidate;
            public static class Audit
            {
                public static Task<OutgoingMessages> LoadAsync(Command command) => Task.FromResult<OutgoingMessages>([new FromMiddlewareLoad()]);
                public static OutgoingMessages Validate(Command command) => [new FromMiddlewareValidate()];
            }
            [Middleware(typeof(Audit))]
            public static class CommandHandler
            {
                public static OutgoingMessages Load(Command command) => [new FromLoad()];
                public static OutgoingMessages Validate(Command command) => [new FromValidate()];
                public static void Handle(Command command) { }
            }
            public static class Endpoint
            {
                public static OutgoingMessages Load(Request request) => [new FromEndpointLoad()];
                public static OutgoingMessages Validate(Request request) => [new FromEndpointValidate()];
                [Wolverine.Http.WolverinePost("/requests")]
                public static void Post(Request request) { }
            }
        }
        """;

    static readonly string[] _sent = ["FromEndpointLoad", "FromEndpointValidate", "FromLoad", "FromMiddlewareLoad", "FromMiddlewareValidate", "FromValidate"];

    DotNetProjectCompilation _project = null!;
    AdapterContribution _combined = null!;
    AdapterContribution _independent = null!;

    void Establish() => _project = CreateProject(Source);

    void Because()
    {
        _combined = Analyze(_project);
        _independent = new WolverineScreenplayAdapter().Analyze(new DotNetAnalysisContext([_project]), new DotNetAdapterOptions());
    }

    static IEnumerable<string> Cascaded(AdapterContribution result) => result.Facts.OfType<RelationshipFact>()
        .Where(_ => _.Definition.Key.Kind == RelationshipKind.Cascades)
        .Select(_ => _.Definition.Key.Target.Value.Split('.')[^1])
        .Order(StringComparer.Ordinal);

    [Fact] void should_compile() => _project.Compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(_ => _.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();
    [Fact] void should_cascade_each_once_from_the_combined_adapter() => Cascaded(_combined).ShouldEqual(_sent);
    [Fact] void should_cascade_each_once_from_the_independent_adapter() => Cascaded(_independent).ShouldEqual(_sent);
}
