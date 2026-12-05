#nullable enable
namespace Otherwild.Content;

/// <summary>What happened to one pack in a mod set load (M0).</summary>
public enum PackStatus
{
    /// <summary>Loaded, at <see cref="PackReport.LoadedPosition"/>.</summary>
    Loaded,
    /// <summary>In the load order, but not loaded: its own errors, or a dependency that isn't loaded (see the reasons).</summary>
    Rejected,
    /// <summary>In the load order and fine, but nothing loaded because a required pack failed.</summary>
    Blocked,
    /// <summary>Installed, not in the load order.</summary>
    Disabled,
    /// <summary>In the load order, not installed.</summary>
    Missing,
    /// <summary>Found, but its manifest can't be read or its pack ID is already used: never a candidate.</summary>
    Unusable,
}

/// <summary>
/// One pack's line in a <see cref="ModLoadReport"/>. Positions are 1-based. <see cref="Overrides"/> lists the IDs this pack
/// overrode (as an overrider, not as the original); each chain says who it overrode and whether a later pack overrode it again.
/// </summary>
public sealed record PackReport
{
    public required string Id { get; init; }
    public string Name { get; init; } = "";
    public string Version { get; init; } = "";
    public string Description { get; init; } = "";
    /// <summary>Where it was found (<c>built-in</c>, <c>mods</c>), and its folder there.</summary>
    public string Location { get; init; } = "";
    public string Folder { get; init; } = "";
    public bool BuiltIn { get; init; }
    public bool Required { get; init; }
    public required PackStatus Status { get; init; }
    public IReadOnlyList<string> Dependencies { get; init; } = [];
    /// <summary>Its place in the load order asked for, if it was in it.</summary>
    public int? RequestedPosition { get; init; }
    /// <summary>Its place in the load order that loaded, if it loaded.</summary>
    public int? LoadedPosition { get; init; }
    /// <summary>Why it isn't loaded, or anything worth knowing about how it loaded, one sentence each.</summary>
    public IReadOnlyList<string> Reasons { get; init; } = [];
    /// <summary>The diagnostics in its files: from the load that rejected it, or from the final load.</summary>
    public IReadOnlyList<ContentDiagnostic> Diagnostics { get; init; } = [];
    /// <summary>The IDs in its own namespace (loaded packs only).</summary>
    public IReadOnlyList<ContentId> Added { get; init; } = [];
    /// <summary>The IDs it overrode in other packs' namespaces (loaded packs only).</summary>
    public IReadOnlyList<ContentOverride> Overrides { get; init; } = [];

    public int Errors => Diagnostics.Count(d => d.Severity == ContentSeverity.Error);
    public int Warnings => Diagnostics.Count(d => d.Severity == ContentSeverity.Warning);

    /// <summary>How many of its own definitions a later pack overrode.</summary>
    public int OverriddenByLater { get; init; }
}

/// <summary>
/// Everything a mod set load decided (M0), for the Mods screen, the log and the runner: the registry (when it loaded),
/// every pack's status and reasons, the final order, and every ID more than one pack defined. <see cref="ModReportText"/>
/// writes it out.
/// </summary>
public sealed record ModLoadReport
{
    /// <summary>The loaded content, or null if nothing could load (<see cref="Failure"/> says why).</summary>
    public ContentRegistry? Registry { get; init; }

    public bool Succeeded => Registry is not null;

    /// <summary>Why nothing loaded, or null.</summary>
    public string? Failure { get; init; }

    /// <summary>The load order asked for.</summary>
    public required LoadOrder Requested { get; init; }

    /// <summary>What loaded, in load order (empty when nothing did).</summary>
    public required LoadOrder Loaded { get; init; }

    /// <summary>
    /// Every pack: loaded ones in load order, then rejected and blocked ones and missing ones in the order asked for, then
    /// disabled ones, then unusable ones.
    /// </summary>
    public required IReadOnlyList<PackReport> Packs { get; init; }

    /// <summary>Every ID more than one loaded pack defined, sorted by ID.</summary>
    public IReadOnlyList<ContentOverride> Overrides { get; init; } = [];

    /// <summary>The final load's diagnostics (the loaded packs').</summary>
    public IReadOnlyList<ContentDiagnostic> Diagnostics { get; init; } = [];

    /// <summary>Things worth knowing that belong to no one pack: order changes, the load order file, folders that aren't packs.</summary>
    public IReadOnlyList<string> Notes { get; init; } = [];

    public string? Fingerprint => Registry?.Fingerprint;

    public PackReport? Find(string id) => Packs.FirstOrDefault(p => p.Id == id);

    public IEnumerable<PackReport> With(PackStatus status) => Packs.Where(p => p.Status == status);

    /// <summary>The loaded packs that aren't built in.</summary>
    public int ModsLoaded => Packs.Count(p => p.Status == PackStatus.Loaded && !p.BuiltIn);

    /// <summary>Packs asked for that didn't load: rejected or missing.</summary>
    public int Problems => Packs.Count(p => p.Status is PackStatus.Rejected or PackStatus.Missing);

    /// <summary>One line: <c>2 packs loaded (1 mod) · 1 rejected · 3 overrides</c>.</summary>
    public string Summary
    {
        get
        {
            if (!Succeeded)
                return "Nothing loaded: " + (Failure ?? "see the report");
            int loaded = Packs.Count(p => p.Status == PackStatus.Loaded);
            var parts = new List<string> { $"{loaded} pack{(loaded == 1 ? "" : "s")} loaded ({ModsLoaded} mod{(ModsLoaded == 1 ? "" : "s")})" };
            int rejected = Packs.Count(p => p.Status == PackStatus.Rejected);
            if (rejected > 0)
                parts.Add($"{rejected} rejected");
            int missing = Packs.Count(p => p.Status == PackStatus.Missing);
            if (missing > 0)
                parts.Add($"{missing} missing");
            if (Overrides.Count > 0)
                parts.Add($"{Overrides.Count} override{(Overrides.Count == 1 ? "" : "s")}");
            return string.Join(" · ", parts);
        }
    }
}
