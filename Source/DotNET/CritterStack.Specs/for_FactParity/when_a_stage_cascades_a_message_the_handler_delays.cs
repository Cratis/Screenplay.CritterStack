// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_FactParity;

/// <summary>A stage that sends a message now is kept when the handler sends the same message later.</summary>
public class when_a_stage_cascades_a_message_the_handler_delays : given.a_native_http_command_comparison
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
                public static Wolverine.OutgoingMessages Before(Start message) => [new Reminder(message.Code)];
                public static Wolverine.OutgoingMessages Handle(Start message) =>
                    [Wolverine.DeliveryExtensions.DelayedFor(new Reminder(message.Code), System.TimeSpan.FromDays(1))];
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
        .ShouldEqual(["delayed", "stage:Before"]);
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

    [Fact] void should_match_the_diagnostics() => Diagnostics(Public).ShouldEqual(Diagnostics(Expected));
    [Fact] void should_not_reuse_a_fact_id_on_the_combined_adapter() => _combined.Diagnostics.ShouldNotContain(_ => _.Code == "GEN0003");
    [Fact] void should_generate_on_the_combined_adapter() => _combined.IsSuccess.ShouldBeTrue();
    [Fact] void should_match_the_source() => Public.Source.ShouldEqual(Expected.Source);
}
