// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_FactParity;

/// <summary>Immediate and delayed delivery of one message stay distinct relationships.</summary>
public class when_a_handler_cascades_one_message_immediately_and_delayed : given.a_native_http_command_comparison
{
    const string Application =
        """
        namespace Wolverine
        {
            public sealed record DeliveryMessage<T>(T Message);
            public class OutgoingMessages : System.Collections.Generic.List<object>;
            public static class DeliveryExtensions
            {
                public static DeliveryMessage<T> DelayedFor<T>(this T message, System.TimeSpan delay) => new(message);
            }
        }
        namespace FactParity
        {
            [Wolverine.WolverineIgnore]
            public sealed class Ignored;
            public sealed record Start(string Code);
            public sealed record Reminder(string Code);
            public static class StartHandler
            {
                public static Wolverine.OutgoingMessages Handle(Start message) =>
                    [new Reminder(message.Code), Wolverine.DeliveryExtensions.DelayedFor(new Reminder(message.Code), System.TimeSpan.FromDays(1))];
            }
        }
        """;

    GeneratedScreenplayDefinition _combined = null!;

    void Because()
    {
        Compare(Application);
        _combined = new CritterStackScreenplayGenerator().Generate([given.fact_vectors.Project($"{Framework}\n{Application}")], new() { Domain = "FactParity" });
    }

    [Fact]
    void should_keep_both_discriminators() => Native.Facts.OfType<RelationshipFact>()
        .Where(_ => _.Definition.Key.Kind == RelationshipKind.Cascades)
        .Select(_ => _.Definition.Key.Discriminator)
        .Order()
        .ToArray()
        .ShouldEqual(["delayed", "immediate"]);
    [Fact]
    void should_give_the_relationships_distinct_ids() => Native.Facts.OfType<RelationshipFact>()
        .Where(_ => _.Definition.Key.Kind == RelationshipKind.Cascades)
        .Select(_ => _.Id)
        .Distinct()
        .Count()
        .ShouldEqual(2);
    [Fact] void should_be_admitted_by_the_real_runner() => IsAdmitted.ShouldBeTrue();
    [Fact] void should_match_the_artifacts() => ArtifactsMatchWithOnlyTheDocumentedDelta().ShouldBeTrue();
    [Fact] void should_match_the_relationships() => Relationships(Public).ShouldEqual(Relationships(Expected));
    [Fact] void should_not_reuse_a_fact_id() => Public.Diagnostics.ShouldNotContain(_ => _.Code == "GEN0003");

    // The compatibility adapter reuses one id for both relationships; this is a documented difference.
    [Fact]
    void should_differ_from_the_combined_adapter_reporting_the_reused_id() =>
        _combined.Diagnostics.Single(_ => _.Code == "GEN0003").Severity.ShouldEqual(GenerationDiagnosticSeverity.Error);

    [Fact] void should_fail_on_the_combined_adapter() => _combined.IsSuccess.ShouldBeFalse();
    [Fact] void should_match_the_source() => Public.Source.ShouldEqual(Expected.Source);
}
