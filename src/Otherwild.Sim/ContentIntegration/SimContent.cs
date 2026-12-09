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

    /// <summary>
    /// The facility kinds and room names the generator builds (step 2.4), so a loot row or room group naming one it
    /// doesn't is a load error. Before <see cref="PlayOptions"/>, which reads it.
    /// </summary>
    public static PlaceNames Places { get; } =
        new(global::Otherwild.Sim.World.Generation.FacilityPrograms.SiteKinds(), global::Otherwild.Sim.World.Generation.FacilityPrograms.RoomNames());

    /// <summary>The options for a load in this mode (authoring or runtime).</summary>
    public static ContentLoadOptions Options(ContentMode mode) => new()
    {
        Mode = mode,
        GameVersion = GameVersion,
        Handlers = Handlers,
        Places = Places,
    };

    /// <summary>
    /// The options every load for play uses (step 2.1): runtime mode, so every definition of every kind must be
    /// runtime-ready, not only the items. A recipe, source or device whose handler this build doesn't know (a misspelling,
    /// say), or a draft narrative entry, is an error at load time rather than something the game trips over later.
    /// </summary>
    public static ContentLoadOptions PlayOptions { get; } = Options(ContentMode.Runtime);

    /// <summary>
    /// Loads the packs for play: what the runner, the tests and the game do before making a session
    /// (<see cref="WorldSession"/>) from the registry. The load is in runtime mode (<see cref="PlayOptions"/>), so
    /// anything that isn't runtime-ready fails it. The result says why if the load failed.
    /// </summary>
    public static ContentLoadResult LoadForPlay(IContentSource source) =>
        ContentLoader.LoadFrom(source, PlayOptions);

    // ---------- mod sets (M0) ----------

    /// <summary>The base game's pack: its ID, the namespace of every ID the sim's own code names.</summary>
    public const string DefaultPackId = "otherwild";

    /// <summary>
    /// Packs every game needs. The sim's code still names <c>otherwild:</c> IDs (loot tables, source placement, the
    /// testbed's kit), so the default pack always loads, until those tables are data too (M1 onwards).
    /// </summary>
    public static IReadOnlyList<string> RequiredPacks { get; } = [DefaultPackId];

    /// <summary>
    /// How the game loads a mod set: as <see cref="LoadForPlay"/>, in runtime mode, with the default pack required. A
    /// definition that isn't runtime-ready is an error in the file of the pack whose definition won, so that pack is
    /// rejected whole, with every pack that depends on it, and the rest load without it (step 2.1; before it, only items
    /// had to be ready).
    /// </summary>
    public static ModSetOptions ModOptions { get; } = new()
    {
        Content = PlayOptions,
        Required = RequiredPacks,
        RequiredReason = "the game's code still names its IDs",
    };

    /// <summary>The load order when none has been chosen: the required packs, nothing else.</summary>
    public static LoadOrder DefaultOrder { get; } = new(RequiredPacks);

    /// <summary>Loads the packs a load order names from these locations (the game's own packs first), and reports on every pack.</summary>
    public static ModLoadReport LoadModSet(IEnumerable<PackFolder> folders, LoadOrder order) =>
        ModSetLoader.Load(PackCatalog.Scan(folders), order, ModOptions);
}
