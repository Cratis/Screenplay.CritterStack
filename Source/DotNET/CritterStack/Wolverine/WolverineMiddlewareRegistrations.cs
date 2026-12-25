// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Screenplay.Generation;
using Microsoft.CodeAnalysis;

namespace Cratis.CritterStack.Screenplay.Wolverine;

sealed record WolverineMiddlewareRegistration(
    INamedTypeSymbol? Type,
    INamedTypeSymbol Owner,
    bool IsHttpEndpoint,
    bool IsResolved,
    SourceRange? Source,
    bool IsMessageScoped = false,
    ITypeSymbol? MessageScope = null,
    bool MatchesByMessageType = false);

/// <summary>
/// The immutable middleware registrations discovered for one project in one analysis pass.
/// </summary>
/// <param name="registrations">The discovered middleware registrations.</param>
sealed class WolverineMiddlewareRegistrations(IEnumerable<WolverineMiddlewareRegistration> registrations)
{
    readonly ImmutableArray<WolverineMiddlewareRegistration> _registrations = [.. registrations];

    public IEnumerable<WolverineMiddlewareRegistration> Unresolved => _registrations.Where(_ => !_.IsResolved);

    public IEnumerable<WolverineMiddlewareApplication> ApplicationsFor(bool isHttpEndpoint, Func<ITypeSymbol, bool> handlesMessagesOf) =>
        _registrations.Where(_ => _.IsResolved && RegistrationCovers(_, isHttpEndpoint) && AppliesTo(_, handlesMessagesOf))
            .Select(_ => new WolverineMiddlewareApplication(_.Type!, _.Source, _.MatchesByMessageType || _.MessageScope is not null, IsRegistered: true));

    public bool HasUnresolvedFor(bool isHttpEndpoint, Func<ITypeSymbol, bool> handlesMessagesOf) =>
        Unresolved.Any(_ => RegistrationCovers(_, isHttpEndpoint) && AppliesTo(_, handlesMessagesOf));

    // A message type registration covers every chain with a matching input type, HTTP endpoints included.
    static bool RegistrationCovers(WolverineMiddlewareRegistration registration, bool isHttpEndpoint) =>
        registration.IsMessageScoped || registration.IsHttpEndpoint == isHttpEndpoint;

    static bool AppliesTo(WolverineMiddlewareRegistration registration, Func<ITypeSymbol, bool> handlesMessagesOf) =>
        registration.MessageScope is null || handlesMessagesOf(registration.MessageScope);
}
