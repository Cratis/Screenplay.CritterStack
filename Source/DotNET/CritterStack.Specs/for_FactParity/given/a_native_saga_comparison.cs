// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_FactParity.given;

/// <summary>Adds the Wolverine saga surface to the native comparisons.</summary>
public abstract class a_native_saga_comparison : a_native_http_command_comparison
{
    protected const string SagaFramework =
        """
        namespace Wolverine.Configuration
        {
            public interface IWolverineReturnType;
        }
        namespace Wolverine.Persistence.Sagas
        {
            [System.AttributeUsage(System.AttributeTargets.Property | System.AttributeTargets.Field)]
            public class SagaIdentityAttribute : System.Attribute;
        }
        namespace Wolverine
        {
            public abstract class Saga
            {
                protected void MarkCompleted() { }
                public int Version { get; set; }
            }
            public abstract record TimeoutMessage(System.TimeSpan DelayTime) : Wolverine.Configuration.IWolverineReturnType;
        }
        """;

    protected IEnumerable<GenerationDiagnostic> Omissions => Native.Diagnostics.Where(_ => _.Code == WolverineDiagnosticCodes.NativeEntryPointOmitted);

    protected bool HasUniqueFactIds => Native.Facts.Select(_ => _.Id).Distinct().Count() == Native.Facts.Count;

    protected IEnumerable<RelationshipFact> NativeRelationships(RelationshipKind kind) =>
        Native.Facts.OfType<RelationshipFact>().Where(_ => _.Definition.Key.Kind == kind);
}
