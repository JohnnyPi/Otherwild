#nullable enable
namespace Otherwild.Content;

public enum ContentMode
{
    /// <summary>Schema and references must be right; definitions that aren't runtime-ready are reported as notes.</summary>
    Authoring,
    /// <summary>As authoring, and every definition must also be runtime-ready: what the game needs to start.</summary>
    Runtime,
}

public sealed record ContentLoadOptions
{
    public static ContentLoadOptions Authoring { get; } = new();
    public static ContentLoadOptions Runtime { get; } = new() { Mode = ContentMode.Runtime };

    public ContentMode Mode { get; init; } = ContentMode.Authoring;

    /// <summary>The game version packs' <c>requires_game</c> is checked against; null skips that check.</summary>
    public SemVersion? GameVersion { get; init; }

    public HandlerRegistry Handlers { get; init; } = HandlerRegistry.Default;

    public YamlLimits Limits { get; init; } = YamlLimits.Default;

    /// <summary>
    /// The load order asked for (M0), as pack IDs: among packs whose dependencies have loaded, the earliest in this list
    /// goes next, so a pack is never placed before its dependencies. Null (the default) orders by priority, then ID.
    /// </summary>
    public IReadOnlyList<string>? PreferredOrder { get; init; }

    /// <summary>
    /// The world's facility kinds and room names (step 2.4): when given, room groups and loot rows that name a place the
    /// world doesn't have are errors. Null (the default) checks none. Not part of the fingerprint.
    /// </summary>
    public PlaceNames? Places { get; init; }
}
