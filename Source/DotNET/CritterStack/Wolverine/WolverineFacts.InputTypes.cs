// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Generation.DotNet;
using Microsoft.CodeAnalysis;

namespace Cratis.CritterStack.Screenplay.Wolverine;

internal static partial class WolverineFacts
{
    internal static bool IsHttpEndpoint(IMethodSymbol method) => ChainEndpointFor(method) is not null;

    // The chain's input type: a message handler's first parameter, or an HTTP endpoint's request body, else its complex query type.
    internal static ITypeSymbol? InputTypeOf(IMethodSymbol method, DotNetProjectCompilation project)
    {
        if (ChainEndpointFor(method) is { } endpoint)
        {
            return EndpointInputType(endpoint, project);
        }

        return method.Parameters is [var message, ..] ? WolverinePolicyDiscovery.MessageTypeOf(message.Type) : null;
    }

    // Wolverine finds no endpoints in an ignored type, so a method it still handles there is a message handler.
    static HttpEndpoint? ChainEndpointFor(IMethodSymbol method) =>
        IsIgnoredType(method.ContainingType) ? null : EndpointFor(method);

    static ITypeSymbol? EndpointInputType(HttpEndpoint endpoint, DotNetProjectCompilation project)
    {
        var parameters = endpoint.Method.Parameters;
        var boundAsRequest = parameters.LastOrDefault(_ => IsBoundAsRequest(_) && MessageElementType(_.Type) is not null);
        var requestType = boundAsRequest ?? parameters.FirstOrDefault(_ => IsRequestBody(endpoint, _, project));
        var queryType = parameters.LastOrDefault(_ => HasAttributeNamed(_, "FromQueryAttribute") && MessageElementType(_.Type) is not null);
        return (requestType ?? queryType)?.Type;
    }

    static bool IsBoundAsRequest(IParameterSymbol parameter) =>
        HasAttributeNamed(parameter, "FromFormAttribute") || HasAttributeNamed(parameter, "AsParametersAttribute");

    static bool IsRequestBody(HttpEndpoint endpoint, IParameterSymbol parameter, DotNetProjectCompilation project) =>
        endpoint.Verb != "GET" &&
        !IsBoundElsewhere(endpoint, parameter) &&
        !parameter.Type.IsAbstract &&
        MessageElementType(parameter.Type) is not null &&
        !IsLoadedOrSupplied(parameter, project);

    static bool IsBoundElsewhere(HttpEndpoint endpoint, IParameterSymbol parameter) =>
        IsBoundAsRequest(parameter) ||
        HasAttributeNamed(parameter, "FromQueryAttribute") ||
        HasAttributeNamed(parameter, "NotBodyAttribute") ||
        HasAttributeNamed(parameter, "FromServicesAttribute") ||
        endpoint.Route?.Contains($"{{{parameter.Name}}}", StringComparison.OrdinalIgnoreCase) == true;

    static bool IsLoadedOrSupplied(IParameterSymbol parameter, DotNetProjectCompilation project) =>
        IsInfrastructureParameter(parameter.Type) ||
        IsAggregateParameter(parameter) ||
        IsStateInputParameter(parameter, project) ||
        WolverineEventStreams.IsEventStream(parameter.Type);

    static bool HasAttributeNamed(IParameterSymbol parameter, string name) =>
        parameter.GetAttributes().Any(_ => _.AttributeClass?.Name == name);
}
