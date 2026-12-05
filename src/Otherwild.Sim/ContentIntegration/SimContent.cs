using Otherwild.Content;

namespace Otherwild.Sim.ContentIntegration;

/// <summary>
/// How the sim loads content: with every handler this build knows (the content library's P5 contracts, implemented
/// as each part of P5 lands, and the item mechanics), and with the game's version. The runner, the
/// tests and Godot all load through this, so they agree on what's runtime-ready and on the fingerprint.
/// </summary>
public static class SimContent
{
    /// <summary>
    /// The content library's P5 handlers this build carries out: gathering from sources (P5a), recipes that make things and
    /// boiling water (P5b), repairs (P5c), and devices that take parts and are switched on (P5d). Before <see cref="Handlers"/>, which reads it.
    /// </summary>
    private static readonly string[] P5Implemented = ["resource.harvest", "process.transform", "process.boil", "process.repair", "device.install_and_activate"];

    /// <summary>The content library's P5 handlers this build carries out.</summary>
    public static IReadOnlyList<string> Implemented => P5Implemented;

    public static HandlerRegistry Handlers { get; } =
        new(HandlerRegistry.Default.WithImplemented(P5Implemented).Contracts.Concat(ItemHandlers.Contracts));

    public static SemVersion? GameVersion { get; } =
        SemVersion.TryParse(SimInfo.Version, out SemVersion version) ? version : null;

    /// <summary>The options for a load in this mode (authoring or runtime).</summary>
    public static ContentLoadOptions Options(ContentMode mode) => new()
    {
        Mode = mode,
        GameVersion = GameVersion,
        Handlers = Handlers,
    };

    /// <summary>
    /// Loads the packs for play: what the runner, the tests and the game do before making a session
    /// (<see cref="WorldSession"/>) from the registry. The load is in authoring mode until P5, because recipes,
    /// sources and devices name handlers that arrive then; the items themselves must all be runtime-ready, which the
    /// session checks when it builds its catalog. The result says why if the load failed.
    /// </summary>
    public static ContentLoadResult LoadForPlay(IContentSource source) =>
        ContentLoader.LoadFrom(source, Options(ContentMode.Authoring));

    // ---------- mod sets (M0) ----------

    /// <summary>The base game's pack: its ID, the namespace of every ID the sim's own code names.</summary>
    public const string DefaultPackId = "otherwild";

    /// <summary>
    /// Packs every game needs. The sim's code still names <c>otherwild:</c> IDs (loot tables, source placement, the
    /// testbed's kit), so the default pack always loads, until those tables are data too (M1 onwards).
    /// </summary>
    public static IReadOnlyList<string> RequiredPacks { get; } = [DefaultPackId];

    /// <summary>
    /// How the game loads a mod set: as <see cref="LoadForPlay"/>, with the default pack required and every item
    /// runtime-ready (the session's item catalog needs them all), so a mod whose item the sim can't use is rejected rather
    /// than stopping the game.
    /// </summary>
    public static ModSetOptions ModOptions { get; } = new()
    {
        Content = Options(ContentMode.Authoring),
        Required = RequiredPacks,
        RequiredReason = "the game's code still names its IDs",
        MustBeRuntimeReady = definition => definition is ItemDefinition,
    };

    /// <summary>The load order when none has been chosen: the required packs, nothing else.</summary>
    public static LoadOrder DefaultOrder { get; } = new(RequiredPacks);

    /// <summary>Loads the packs a load order names from these locations (the game's own packs first), and reports on every pack.</summary>
    public static ModLoadReport LoadModSet(IEnumerable<PackFolder> folders, LoadOrder order) =>
        ModSetLoader.Load(PackCatalog.Scan(folders), order, ModOptions);
}
