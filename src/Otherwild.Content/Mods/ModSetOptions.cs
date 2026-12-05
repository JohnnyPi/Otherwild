#nullable enable
namespace Otherwild.Content;

/// <summary>How <see cref="ModSetLoader"/> loads a mod set (M0).</summary>
public sealed record ModSetOptions
{
    /// <summary>The loader's options. Its <see cref="ContentLoadOptions.PreferredOrder"/> is replaced by the load order.</summary>
    public ContentLoadOptions Content { get; init; } = ContentLoadOptions.Authoring;

    /// <summary>
    /// Packs that always load, listed in the load order or not. If one is missing or has errors, nothing loads.
    /// </summary>
    public IReadOnlyList<string> Required { get; init; } = [];

    /// <summary>Why the required packs are required, for the load report.</summary>
    public string RequiredReason { get; init; } = "";

    /// <summary>
    /// Definitions that must be runtime-ready even in an authoring load (the sim's items, say): one that isn't counts as an
    /// error against the pack that defined it, so that pack is rejected. Null checks none.
    /// </summary>
    public Func<ContentDefinition, bool>? MustBeRuntimeReady { get; init; }
}
