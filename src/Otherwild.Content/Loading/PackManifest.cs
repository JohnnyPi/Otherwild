#nullable enable
namespace Otherwild.Content;

/// <summary>
/// A pack's <c>pack.yaml</c> (<c>schema: otherwild.pack/v1</c>). The pack ID is the namespace of every ID the
/// pack defines. <see cref="Priority"/> orders packs that don't depend on each other when no load order is given.
/// A pack overrides another's definition only by writing the ID with that pack's namespace (<c>otherwild:flashlight</c>),
/// and only when it depends on that pack; several packs may override the same ID, and the last in load order wins
/// (M0). Every override is recorded in <see cref="ContentRegistry.Overrides"/>.
/// </summary>
public sealed record PackManifest
{
    public required string Id { get; init; }
    public string Name { get; init; } = "";
    public string Description { get; init; } = "";
    public required SemVersion Version { get; init; }

    /// <summary>The game versions the pack works with, or null for any.</summary>
    public VersionRange? RequiresGame { get; init; }

    public IReadOnlyList<PackDependency> Dependencies { get; init; } = [];
    public int Priority { get; init; }

    /// <summary>Folders inside the pack that hold its definitions, relative to the pack folder.</summary>
    public IReadOnlyList<string> ContentRoots { get; init; } = [];

    /// <summary>
    /// Definitions in a dependency's namespace that this pack overrides, qualified. Optional since M0 (writing the
    /// qualified ID is enough); an entry here that none of the pack's files defines is still an error.
    /// </summary>
    public IReadOnlyList<ContentId> Replaces { get; init; } = [];

    /// <summary>The manifest's path inside the content source.</summary>
    public required string ManifestPath { get; init; }

    /// <summary>The pack folder inside the content source, ending in '/', or "" when the source is the pack.</summary>
    public required string Root { get; init; }

    public bool DependsOn(string packId) => Dependencies.Any(d => d.Id == packId);
}

/// <summary>A dependency: a pack ID and, optionally, the versions accepted.</summary>
public sealed record PackDependency(string Id, VersionRange? Version);
