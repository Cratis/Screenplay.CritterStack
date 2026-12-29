// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Generation;
using Microsoft.CodeAnalysis;

namespace Cratis.CritterStack.Screenplay.Marten;

sealed record MartenReadModelIdentity(ArtifactKey Artifact, string? Member, Evidence Evidence);

sealed class MartenReadModelIdentities
{
    readonly List<(ArtifactKey Artifact, ProjectionRegistration Registration)> _projections = [];

    public void Observe(ArtifactKey artifact, ProjectionRegistration registration) => _projections.Add((artifact, registration));

    public IEnumerable<MartenReadModelIdentity> Resolve(IEnumerable<MartenDocumentObservation> observations)
    {
        var configurations = observations.Where(observation => observation.HasExplicitIdentity)
            .ToLookup(observation => observation.Type, SymbolEqualityComparer.Default);
        foreach (var (artifact, registration) in _projections)
        {
            var sameOwnership = configurations[registration.Model].Where(observation => observation.Ownership == registration.Ownership).ToArray();
            var configured = sameOwnership.Where(observation => BelongsTo(observation, registration)).ToArray();
            var identity = HasUnboundConfiguration(sameOwnership, registration)
                ? null
                : MartenDocumentIdentityFacts.ProvenMemberFor(registration.Model, configured);
            yield return new(artifact, RepresentedMember(registration.Model, identity), configured.FirstOrDefault()?.Evidence ?? registration.Evidence);
        }
    }

    static bool BelongsTo(MartenDocumentObservation observation, ProjectionRegistration registration) =>
        registration.Ownership.Scope is not null || (registration.OptionsReceiver is not null &&
            SymbolEqualityComparer.Default.Equals(registration.OptionsReceiver, observation.IdentityOptions));

    static bool HasUnboundConfiguration(MartenDocumentObservation[] observations, ProjectionRegistration registration) =>
        registration.Ownership.Scope is null && observations.Any(observation =>
            registration.OptionsReceiver is null || observation.IdentityOptions is null);

    static string? RepresentedMember(INamedTypeSymbol model, ISymbol? identity)
    {
        if (identity is not IPropertySymbol property || !SymbolEqualityComparer.Default.Equals(property.ContainingType, model)) return null;
        var name = MartenDocumentMembers.PropertyName(property.Name);
        var matches = MartenDocumentMembers.PropertiesOf(model).Where(candidate =>
            SymbolEqualityComparer.Default.Equals(candidate.ContainingType, model) && MartenDocumentMembers.PropertyName(candidate.Name) == name).ToArray();
        return matches.Length == 1 && SymbolEqualityComparer.Default.Equals(matches[0], property) ? name : null;
    }
}
