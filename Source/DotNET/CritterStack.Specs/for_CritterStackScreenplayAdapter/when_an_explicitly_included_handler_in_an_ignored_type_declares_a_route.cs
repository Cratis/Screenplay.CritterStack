// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_CritterStackScreenplayAdapter;

/// <summary>Wolverine finds a handler, not an endpoint, in an ignored type that is registered explicitly.</summary>
public class when_an_explicitly_included_handler_in_an_ignored_type_declares_a_route : given.a_wolverine_attribute_middleware_application
{
    const string Source =
        """
        namespace Wolverine.Attributes
        {
            public class WolverineIgnoreAttribute : System.Attribute;
        }
        namespace Included
        {
            using Wolverine;
            using Wolverine.Attributes;
            public record ShipOrder;
            public record OrderChecked;
            [WolverineIgnore]
            public class ShipOrderHandler
            {
                [WolverineBefore(MiddlewareScoping.MessageHandlers)]
                public static OutgoingMessages Validate(ShipOrder command) => [new OrderChecked()];
                [Wolverine.Http.WolverinePost("/ship")]
                public static void Handle(ShipOrder command, Marten.IDocumentSession session) => session.Store(command);
            }
            public static class Configuration
            {
                public static void Configure(WolverineOptions options) => options.Discovery.IncludeType<ShipOrderHandler>();
            }
        }
        """;

    DotNetProjectCompilation _project = null!;
    AdapterContribution _result = null!;

    void Establish() => _project = CreateProject(Source);

    void Because() => _result = Analyze(_project);

    [Fact] void should_compile() => _project.Compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(_ => _.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();
    [Fact]
    void should_scope_its_validation_method_as_a_handler() => _result.Facts.OfType<RelationshipFact>()
        .Count(_ => _.Definition.Key.Kind == RelationshipKind.Cascades && _.Definition.Key.Target.Value.EndsWith(".OrderChecked", StringComparison.Ordinal))
        .ShouldEqual(1);
}
