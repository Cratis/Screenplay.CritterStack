// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Generation;
using Cratis.Screenplay.Generation.DotNet;
using Microsoft.CodeAnalysis;

namespace Cratis.CritterStack.Screenplay.Marten;

sealed record MartenReadModelIdentity(ArtifactKey Artifact, string? Member, Evidence Evidence);

sealed record MartenReadModelProjection(ArtifactKey Artifact, ProjectionRegistration Registration);

sealed class MartenReadModelIdentities(DotNetAnalysisContext context)
{
    // Use solution-wide type subjects even when the artifact was emitted with compatibility placement.
    readonly CritterStackSubjectResolver _subjects = new(context);
    readonly List<(SubjectId Model, MartenReadModelProjection Projection)> _projections = [];
    readonly List<(SubjectId Model, MartenDocumentObservation Observation)> _configurations = [];

    public void ObserveProjections(DotNetProjectCompilation project, IEnumerable<MartenReadModelProjection> projections) =>
        _projections.AddRange(projections.Select(projection => (_subjects.SubjectForType(project, projection.Registration.Model), projection)));

    public void ObserveConfiguration(DotNetProjectCompilation project, MartenDocumentObservation observation)
    {
        if (observation.HasExplicitIdentity)
        {
            _configurations.Add((_subjects.SubjectForType(project, observation.Type), observation));
        }
    }

    public IEnumerable<MartenReadModelIdentity> Resolve()
    {
        var configurations = _configurations.ToLookup(configuration => configuration.Model, configuration => configuration.Observation);
        foreach (var (model, (artifact, registration)) in _projections)
        {
            var relevant = configurations[model].Where(observation => !BelongsToAnotherStore(observation, registration)).ToArray();
            var identity = relevant.All(observation => BelongsTo(observation, registration))
                ? MartenDocumentIdentityFacts.ProvenMemberFor(registration.Model, relevant)
                : null;
            yield return new(artifact, RepresentedMember(registration.Model, identity), relevant.FirstOrDefault()?.Evidence ?? registration.Evidence);
        }
    }

    // Without an options receiver, as in a MartenRegistry, ownership is only a default and proves no store.
    static bool HasProvenStore(MartenDocumentObservation observation) =>
        observation.IdentityOptions is not null && observation.Ownership.Kind == BackendOwnershipKind.Exact;

    static bool BelongsTo(MartenDocumentObservation observation, ProjectionRegistration registration) =>
        observation.Ownership == registration.Ownership &&
        (HasProvenStore(observation) ||
            (registration.Ownership.Kind == BackendOwnershipKind.LegacyUnscoped && registration.OptionsReceiver is not null &&
                SymbolEqualityComparer.Default.Equals(registration.OptionsReceiver, observation.IdentityOptions)));

    static bool BelongsToAnotherStore(MartenDocumentObservation observation, ProjectionRegistration registration)
    {
        if (registration.Ownership.Kind == BackendOwnershipKind.Exact && HasProvenStore(observation))
        {
            return observation.Ownership != registration.Ownership;
        }

        return registration.OptionsReceiver is IParameterSymbol projectionOptions && observation.IdentityOptions is IParameterSymbol identityOptions &&
            projectionOptions.Ordinal != identityOptions.Ordinal &&
            SymbolEqualityComparer.Default.Equals(projectionOptions.ContainingSymbol, identityOptions.ContainingSymbol);
    }

    static string? RepresentedMember(INamedTypeSymbol model, ISymbol? identity)
    {
        if (identity is not IPropertySymbol property || !SymbolEqualityComparer.Default.Equals(property.ContainingType, model)) return null;
        var name = MartenDocumentMembers.PropertyName(property.Name);
        var matches = MartenDocumentMembers.PropertiesOf(model).Where(candidate =>
            SymbolEqualityComparer.Default.Equals(candidate.ContainingType, model) && MartenDocumentMembers.PropertyName(candidate.Name) == name).ToArray();
        return matches.Length == 1 && SymbolEqualityComparer.Default.Equals(matches[0], property) ? name : null;
    }
}
