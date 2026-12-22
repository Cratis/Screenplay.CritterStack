// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_CritterStackEnumConcepts;

public class when_an_enum_would_capture_an_independent_commands_unbound_type_name : given.an_enum_application
{
    DotNetProjectCompilation _project = null!;
    SubjectId _enumSubject = null!;
    GeneratedScreenplayDefinition _unbound = null!;
    GeneratedScreenplayDefinition _boundToEnum = null!;

    void Establish()
    {
        _project = CreateProject(declaration: "public enum Status { Draft, Placed }", propertyType: "Status");
        _enumSubject = _project.SubjectForType(_project.Compilation.GetTypeByMetadataName("Ordering.Status")!);
    }

    void Because()
    {
        _unbound = ComposeWithCommand(observedType: null);
        _boundToEnum = ComposeWithCommand(_enumSubject);
    }

    [Fact] void should_withdraw_the_enum_concept() => ConceptSubjects(_unbound).ShouldNotContain(_enumSubject);
    [Fact] void should_report_critterstack0003_once() => _unbound.Diagnostics.Count(diagnostic => diagnostic.Code == "CRITTERSTACK0003").ShouldEqual(1);
    [Fact] void should_keep_the_enum_concept_when_the_member_binds_to_its_subject() => ConceptSubjects(_boundToEnum).ShouldContain(_enumSubject);

    GeneratedScreenplayDefinition ComposeWithCommand(SubjectId? observedType) => new CritterStackScreenplayGenerator(
        [new CritterStackScreenplayAdapter(), new IndependentCommandAdapter(observedType)])
        .Generate([_project], new CritterStackScreenplayOptions { Domain = "Ordering" });

    static IEnumerable<SubjectId> ConceptSubjects(GeneratedScreenplayDefinition result) => result.Graph.Artifacts
        .Where(artifact => artifact.Key.Kind == ArtifactKind.Concept)
        .Select(artifact => artifact.Key.Subject);

    sealed class IndependentCommandAdapter(SubjectId? observedType) : IDotNetScreenplayAdapter
    {
        public AdapterIdentity Identity { get; } = new() { Id = "independent-command", Version = "1.0.0" };

        public bool CanAnalyze(DotNetAnalysisContext context) => true;

        public AdapterContribution Analyze(DotNetAnalysisContext context, DotNetAdapterOptions options)
        {
            var subject = new SubjectId { Value = "dotnet://Tracking/Tracking.UpdateStatus" };
            var command = new ArtifactKey { Subject = subject, Kind = ArtifactKind.Command };
            var member = new ArtifactMemberKey { Artifact = command, Name = "status" };
            var evidence = new Evidence { Adapter = Identity, Strength = EvidenceStrength.Exact };
            return new AdapterContribution
            {
                Adapter = Identity,
                Facts =
                [
                    new ArtifactDeclarationFact
                    {
                        Id = new FactId { Value = "independent-command:declaration" },
                        Subject = subject,
                        Evidence = evidence,
                        Definition = new ArtifactDeclarationDefinition { Artifact = command, Name = "UpdateStatus" }
                    },
                    new ArtifactMemberDeclarationFact
                    {
                        Id = new FactId { Value = "independent-command:member" },
                        Subject = subject,
                        Evidence = evidence,
                        Definition = new ArtifactMemberDeclarationDefinition { Member = member, DeclarationOrder = 0 }
                    },
                    new ArtifactMemberTypeUseFact
                    {
                        Id = new FactId { Value = "independent-command:type" },
                        Subject = subject,
                        Evidence = evidence,
                        Definition = new ArtifactMemberTypeUseDefinition
                        {
                            Member = member,
                            Type = new TypeUseDefinition { Name = "Status", Shape = [TypeUseShapeKind.Named], ObservedTypeSubject = observedType }
                        }
                    },
                    new ArtifactPlacementFact
                    {
                        Id = new FactId { Value = "independent-command:placement" },
                        Subject = subject,
                        Artifact = command,
                        Evidence = evidence,
                        Placement = new ArtifactPlacement { Module = "Tracking", Features = ["Orders"], Slice = "UpdateStatus", SliceKind = GenerationSliceKind.StateChange }
                    }
                ]
            };
        }
    }
}
