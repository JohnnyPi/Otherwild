using Otherwild.Content;
using Otherwild.Sim.ContentIntegration;

namespace Otherwild.Sim.World;

/// <summary>
/// A fire pit someone dug (P5b): a hole in the ground, in island metres. What burns in it is an ordinary
/// <see cref="Simulation.Fires"/> fire, lit and fed like any other, but the pit holds it: it passes no heat to the
/// ground around, and it burns only the wood laid in it, never the tile. While it's cold the pit keeps the wood
/// laid in it (<see cref="Fuel"/>) and whether there's tinder under it.
/// </summary>
public sealed class FirePit
{
    internal FirePit(long x, long y)
    {
        X = x;
        Y = y;
    }

    /// <summary>Where it is, in island metres (a pit stays where it was dug, however the window moves).</summary>
    public long X { get; }

    public long Y { get; }

    /// <summary>The wood laid in it while it's cold, in fire steps (2 s each). Once it's lit the fire holds it.</summary>
    public int Fuel { get; internal set; }

    /// <summary>Whether tinder is laid under the wood: it catches from a match or a lighter.</summary>
    public bool Tinder { get; internal set; }
}

/// <summary>Fire pits: digging, what feeds one, and how it lights. First guesses for tuning.</summary>
public static class PitRules
{
    /// <summary>Digging a pit takes this long: a minute of action time (10 game minutes).</summary>
    public const int DigTicks = 6000;

    /// <summary>How loud digging is: scraping earth and setting stones.</summary>
    public const int DigLoudness = 8;

    /// <summary>Laying a piece of fuel in a pit takes this long.</summary>
    public const int FeedTicks = 300;

    /// <summary>
    /// The most a pit holds, in fire steps: 30 action minutes (5 game hours), the fixture's 1800 s. Counts what's
    /// burning and what's laid.
    /// </summary>
    public const int MaxFuel = 900;

    /// <summary>
    /// How readily laid wood catches, bone dry: on tinder a match or a lighter lights it at once (40 + 100), on bare
    /// wood only something hotter has a chance (a flare or a torch: 60 + 30, against 100 ± 15).
    /// </summary>
    public const int TinderBurnable = 100, WoodBurnable = 30;

    /// <summary>How much of the wet laid wood takes up: rain on a cold pit makes it hard to light.</summary>
    public const int SoakPercent = 50;

    /// <summary>How hot a pit fire burns at most: a cooking fire, not a blaze.</summary>
    public const int MaxIntensity = 60;

    /// <summary>The ground a pit can be dug in with bare hands: earth, sand, burnt ground, and soft growth you clear first.</summary>
    public static bool Diggable(CoverType cover) => cover is CoverType.Grass or CoverType.TallGrass or CoverType.Scrub
        or CoverType.Ferns or CoverType.Sand or CoverType.Mud or CoverType.Ash;

    /// <summary>Ground a pit can be dug in once it's cleared with a machete or a shovel (P5b-2): sparse jungle. Dense jungle never.</summary>
    public static bool ClearableWithTool(CoverType cover) => cover == CoverType.SparseJungle;

    /// <summary>The Field Shovel (the catalog's ITM-TOL-011): it clears sparse jungle, and digs a pit in half the time.</summary>
    public static readonly ContentId Shovel = new("otherwild:field-shovel");

    /// <summary>What clears sparse jungle for a pit: a machete or a shovel.</summary>
    public static readonly IReadOnlyList<ContentId> ClearingTools = [OtherwildItems.Machete, Shovel];

    /// <summary>How long digging takes with a shovel, as a percentage of digging by hand.</summary>
    public const int ShovelPercent = 50;

    /// <summary>Clearing the undergrowth first, on top of the digging: half a minute of action time.</summary>
    public const int ClearTicks = 3000;

    /// <summary>
    /// What a piece of each fuel gives, in fire steps (2 s each), and whether it's tinder. A driftwood log burns 10
    /// action minutes (the fixture's 600 s an ignition); kindling a little; tinder a moment, but it lights the rest.
    /// Anything not listed won't go in a pit. A C# table until fuels are content (P11).
    /// </summary>
    public static readonly IReadOnlyDictionary<ContentId, (int Steps, bool Tinder)> Fuels = new Dictionary<ContentId, (int, bool)>
    {
        [new ContentId("otherwild:driftwood")] = (300, false), // a piece of driftwood
        [new ContentId("otherwild:straight-branch")] = (150, false), // a straight branch
        [OtherwildItems.Stick] = (90, false),
        [new ContentId("otherwild:coconut-husk")] = (45, false), // a coconut husk
        [new ContentId("otherwild:palm-fronds")] = (20, false), // a palm frond
        [OtherwildItems.Rag] = (20, true), // a dry rag catches from a lighter (D2b)
        [new ContentId("otherwild:dry-tinder")] = (10, true), // a handful of dry tinder
    };

    /// <summary>The fuel value of an item kind, or null if it doesn't go in a pit.</summary>
    public static (int Steps, bool Tinder)? FuelOf(ContentId kind) => Fuels.TryGetValue(kind, out var fuel) ? fuel : null;
}
