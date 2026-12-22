// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.CritterStack.Screenplay;

/// <summary>
/// Holds the only set of framework references for specification compilations.
/// </summary>
/// <remarks>Each separate set loads all framework metadata again, which made the specification run use about 15 GB.</remarks>
static class SharedPlatformReferences
{
    /// <summary>
    /// Gets a reference to every trusted platform assembly.
    /// </summary>
    public static IReadOnlyList<MetadataReference> All { get; } =
    [
        .. ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Select(path => MetadataReference.CreateFromFile(path))
    ];
}
