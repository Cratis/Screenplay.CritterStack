// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Generation.DotNet;
using Microsoft.CodeAnalysis;

namespace Cratis.CritterStack.Screenplay.Wolverine;

internal static partial class WolverineFacts
{
    internal static bool IsHttpEndpoint(IMethodSymbol method) => EndpointFor(method) is not null;

    // The chain's input type: a message handler's first parameter, or an HTTP endpoint's request body, else its complex query type.
    internal static ITypeSymbol? InputTypeOf(IMethodSymbol method, DotNetProjectCompilation project)
    {
        if (EndpointFor(method) is not { } endpoint)
        {
            return method.Parameters is [var message, ..] ? WolverinePolicyDiscovery.MessageTypeOf(message.Type) : null;
        }

        ITypeSymbol? requestType = null;
        ITypeSymbol? queryType = null;
        foreach (var parameter in method.Parameters)
        {
            if (HasAttributeNamed(parameter, "FromFormAttribute") || HasAttributeNamed(parameter, "AsParametersAttribute"))
            {
                requestType = MessageElementType(parameter.Type) is null ? requestType : parameter.Type;
            }
            else if (HasAttributeNamed(parameter, "FromQueryAttribute"))
            {
                queryType = MessageElementType(parameter.Type) is null ? queryType : parameter.Type;
            }
            else if (requestType is null && IsRequestBody(endpoint, parameter, project))
            {
                requestType = parameter.Type;
            }
        }

        return requestType ?? queryType;
    }

    static bool IsRequestBody(HttpEndpoint endpoint, IParameterSymbol parameter, DotNetProjectCompilation project) =>
        endpoint.Verb != "GET" &&
        !parameter.Type.IsAbstract &&
        MessageElementType(parameter.Type) is not null &&
        !IsInfrastructureParameter(parameter.Type) &&
        !IsAggregateParameter(parameter) &&
        !IsStateInputParameter(parameter, project) &&
        !WolverineEventStreams.IsEventStream(parameter.Type) &&
        !HasAttributeNamed(parameter, "NotBodyAttribute") &&
        !HasAttributeNamed(parameter, "FromServicesAttribute") &&
        endpoint.Route?.Contains($"{{{parameter.Name}}}", StringComparison.OrdinalIgnoreCase) != true;

    static bool HasAttributeNamed(IParameterSymbol parameter, string name) =>
        parameter.GetAttributes().Any(_ => _.AttributeClass?.Name == name);
}
