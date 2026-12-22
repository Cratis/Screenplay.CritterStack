// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json;

namespace Cratis.CritterStack.Screenplay.for_FactParity;

public class when_marten_and_wolverine_share_an_event_and_enum : given.a_wolverine_event_sourcing_comparison
{
    const string Application = """
        namespace Marten.Events.Projections
        {
            public sealed class ProjectionOptions { public void Snapshot<T>() { } }
        }

        namespace FactParity
        {
            using JasperFx.Events;
            using Wolverine.Persistence.EventSourcing;

            public enum Status { Pending, Confirmed }
            public sealed record Account(System.Guid Id);
            public sealed record SetStatus(System.Guid AccountId, Status Status);
            public sealed record StatusSet(System.Guid Id, Status Status);

            public static class SetStatusHandler
            {
                public static void Handle(SetStatus command, [WriteModel] IEventStream<Account> account) =>
                    account.AppendOne(new StatusSet(command.AccountId, command.Status));
            }
            public sealed record StatusHistory(System.Guid Id, Status Latest)
            {
                public static StatusHistory Create(StatusSet recorded) => new(recorded.Id, recorded.Status);
            }
            public static class History
            {
                public static void Register(Marten.Events.Projections.ProjectionOptions projections) => projections.Snapshot<StatusHistory>();
            }
        }
        """;

    GeneratedScreenplayDefinition _forward = null!;
    GeneratedScreenplayDefinition _reverse = null!;
    GeneratedScreenplayDefinition _combined = null!;

    void Because()
    {
        CompareWithMarten($"{EventFramework}\n{Application}");
        var marten = new MartenScreenplayAdapter();
        var wolverine = new WolverineScreenplayAdapter();
        var options = new CritterStackScreenplayOptions { Domain = "FactParity" };
        _forward = new CritterStackScreenplayGenerator([marten, wolverine]).Generate([ComparedProject], options);
        _reverse = new CritterStackScreenplayGenerator([wolverine, marten]).Generate([ComparedProject], options);
        _combined = new CritterStackScreenplayGenerator().Generate([ComparedProject], options);
    }

    [Theory]
    [InlineData(ArtifactKind.Event, "StatusSet")]
    [InlineData(ArtifactKind.Concept, "Status")]
    void should_resolve_a_single_artifact_supported_by_both_adapters(ArtifactKind kind, string name)
    {
        var artifact = _forward.Graph.Artifacts.Single(_ => _.Key.Kind == kind && _.Variants.Any(variant => variant.Definition.Name == name));
        artifact.Variants.Single().Evidence.Select(_ => _.Adapter.Id).Distinct().ShouldContainOnly("marten", "wolverine");
    }

    [Fact] void should_bind_the_event_member_to_the_enum_concept() => _forward.Graph.Artifacts.Single(_ => _.Key.Kind == ArtifactKind.Event && _.Variants.Single().Definition.Name == "StatusSet")
        .Variants.Single().Definition.Properties.Single(_ => _.Name == "status").Type.TargetArtifactKind.ShouldEqual(ArtifactKind.Concept);
    [Fact]
    void should_verify_in_either_roster_order()
    {
        var options = new CritterStackScreenplayOptions { Domain = "FactParity" };
        var martenOnly = new CritterStackScreenplayGenerator([new MartenScreenplayAdapter()]).Generate([ComparedProject], options);
        var wolverineOnly = new CritterStackScreenplayGenerator([new WolverineScreenplayAdapter()]).Generate([ComparedProject], options);
        var results = new[] { ("Marten", martenOnly), ("Wolverine", wolverineOnly), ("Marten first", _forward), ("Wolverine first", _reverse) };
        var errors = results.SelectMany(result => result.Item2.Diagnostics
            .Where(_ => _.Severity == GenerationDiagnosticSeverity.Error)
            .Select(_ => $"{result.Item1}: {_.Code} {_.Message}"));
        string.Join('\n', errors).ShouldEqual(string.Empty);
    }
    [Fact] void should_place_the_event_with_its_command() => PlacementOf(_forward, ArtifactKind.Event, "StatusSet").ShouldEqual(PlacementOf(_forward, ArtifactKind.Command, "SetStatus"));
    [Fact] void should_place_the_event_as_the_combined_adapter_marten_first() => PlacementOf(_forward, ArtifactKind.Event, "StatusSet").ShouldEqual(PlacementOf(_combined, ArtifactKind.Event, "StatusSet"));
    [Fact] void should_place_the_event_as_the_combined_adapter_wolverine_first() => PlacementOf(_reverse, ArtifactKind.Event, "StatusSet").ShouldEqual(PlacementOf(_combined, ArtifactKind.Event, "StatusSet"));
    [Fact] void should_resolve_identical_json_in_either_roster_order() => JsonSerializer.Serialize(_forward.Graph).ShouldEqual(JsonSerializer.Serialize(_reverse.Graph));

    static string PlacementOf(GeneratedScreenplayDefinition result, ArtifactKind kind, string name)
    {
        var key = result.Graph.Artifacts.Single(_ => _.Key.Kind == kind && _.Variants.Any(variant => variant.Definition.Name == name)).Key;
        var placement = result.Graph.Placements.Single(_ => _.Artifact == key).EffectiveVariants.Single().Placement;
        return $"{placement.Module}/{string.Join('/', placement.Features)}/{placement.Slice}:{placement.SliceKind}";
    }
}
