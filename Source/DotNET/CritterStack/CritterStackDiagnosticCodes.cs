// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay;

/// <summary>
/// Defines stable diagnostics produced while analyzing source shared by the Marten and Wolverine conventions.
/// </summary>
/// <remarks>
/// The enum codes 0001, 0002, 0003 and 0005 are the published equivalents of Generation's
/// <c>DOTNETENUM0001</c>, <c>DOTNETENUM0002</c>, <c>DOTNETENUM0003</c> and <c>DOTNETENUM0005</c>.
/// </remarks>
public static class CritterStackDiagnosticCodes
{
    /// <summary>
    /// A [Flags] enum used by an emitted artifact permits value combinations that an enumeration concept cannot represent,
    /// so it is not declared as a concept and its uses keep the plain type name without a concept reference.
    /// </summary>
    public const string FlagsEnumOmitted = "CRITTERSTACK0001";

    /// <summary>
    /// An enum used by an emitted artifact has no named values, or has values that collide or are not valid identifiers
    /// after Screenplay naming, so it is not declared as a concept and its uses keep the plain type name without a concept reference.
    /// </summary>
    public const string EnumValuesUnsupported = "CRITTERSTACK0002";

    /// <summary>
    /// An enum used by an emitted artifact shares its concept name with another source subject's concept, or with a different
    /// type used without a concept reference, so the enum is not declared as a concept and its uses keep the plain type name
    /// without a concept reference; non-enum concepts are kept.
    /// </summary>
    public const string EnumConceptNameConflict = "CRITTERSTACK0003";

    /// <summary>
    /// Source placement put artifacts of more than one slice kind in one slice, so they were split by artifact.
    /// </summary>
    public const string MixedSliceKindsSplit = "CRITTERSTACK0004";

    /// <summary>
    /// An enum's member numbers cannot be represented as distinct 32-bit signed integers (for example aliases or wider values), so the enum is not declared as a concept.
    /// </summary>
    public const string EnumNumbersNotPreserved = "CRITTERSTACK0005";
}
