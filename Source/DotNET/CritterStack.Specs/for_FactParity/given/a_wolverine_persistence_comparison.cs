// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay.for_FactParity.given;

/// <summary>The shared Wolverine persistence contracts for source-native parity fixtures.</summary>
public abstract class a_wolverine_persistence_comparison : a_native_http_command_comparison
{
    protected const string PersistenceFramework =
        """
        namespace Wolverine.Persistence
        {
            [System.AttributeUsage(System.AttributeTargets.Parameter)]
            public sealed class EntityAttribute(string? key = null) : System.Attribute
            {
                public bool Required { get; set; } = true;
            }
            [System.AttributeUsage(System.AttributeTargets.Parameter)]
            public sealed class FirstOrDefaultAttribute : System.Attribute;
            [System.AttributeUsage(System.AttributeTargets.Parameter)]
            public sealed class QueryableAttribute : System.Attribute;
            public interface IStorageAction<T>;
            public static class Storage
            {
                public static IStorageAction<T> Insert<T>(T entity) => default!;
                public static IStorageAction<T> Update<T>(T entity) => default!;
                public static IStorageAction<T> Delete<T>(T entity) => default!;
            }
        }
        namespace Wolverine.Http
        {
            public sealed class WolverineGetAttribute(string route) : System.Attribute;
        }
        """;

    protected IEnumerable<GenerationDiagnostic> Omissions => Native.Diagnostics.Where(_ => _.Code == WolverineDiagnosticCodes.NativeEntryPointOmitted);

    protected IEnumerable<RelationshipDefinition> NativeReads => Native.Facts.OfType<RelationshipFact>()
        .Select(_ => _.Definition)
        .Where(_ => _.Key.Kind == RelationshipKind.Reads);
}
