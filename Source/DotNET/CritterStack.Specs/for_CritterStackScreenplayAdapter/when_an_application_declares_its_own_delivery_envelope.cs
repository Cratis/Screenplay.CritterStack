// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_CritterStackScreenplayAdapter;

/// <summary>Only the envelopes of Wolverine stand for the message they carry.</summary>
public class when_an_application_declares_its_own_delivery_envelope : given.a_wolverine_attribute_middleware_application
{
    const string Source =
        """
        namespace App
        {
            using Wolverine;
            public record ShipOrder;
            public record Audit;
            public record Receipt;
            public record ScheduledMessage<T>;
            public record DeliveryMessage<T>;
            public static class ShipOrderHandler
            {
                public static OutgoingMessages Handle(ShipOrder command) =>
                    [new ScheduledMessage<Audit>(), new DeliveryMessage<Receipt>()];
            }
        }
        """;

    DotNetProjectCompilation _project = null!;
    AdapterContribution _result = null!;

    void Establish() => _project = CreateProject(Source);

    void Because() => _result = Analyze(_project);

    [Fact] void should_compile() => _project.Compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(_ => _.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();

    [Theory]
    [InlineData("ScheduledMessage`1", true)]
    [InlineData("DeliveryMessage`1", true)]
    [InlineData("Audit", false)]
    [InlineData("Receipt", false)]
    void should_list_the_type_of_the_application_as_itself(string name, bool listed) => _result.Facts.OfType<RelationshipFact>()
        .Where(_ => _.Definition.Key.Kind == RelationshipKind.Cascades)
        .Select(_ => _.Definition.Key.Target.Value.Split('.')[^1])
        .Contains(name)
        .ShouldEqual(listed);
}
