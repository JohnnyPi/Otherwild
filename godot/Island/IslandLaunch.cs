#nullable enable
using BlueHarvest.Sim.Campaigns;
using BlueHarvest.Sim.World.Generation;

namespace BlueHarvest.Game.Island;

/// <summary>
/// What the play scene should start on. The island explorer fills this in before switching scenes
/// ("walk here"); when it is empty the play scene loads the testbed map as before. It also lets the
/// explorer come back to the island it had generated.
/// <para>
/// Campaigns (P3d): the slot picker asks the explorer to choose a new campaign's island
/// (<see cref="ChooseIslandFor"/>), whose walk then starts the campaign; Continue asks the play scene to put a
/// slot's save back (<see cref="Resume"/>). A walk from the explorer with no campaign asked for stays an unsaved walk.
/// </para>
/// </summary>
public static class IslandLaunch
{
    /// <summary>The generated island, kept between scenes.</summary>
    public static IslandWorld? World { get; private set; }
    public static IslandChunker? Chunker { get; private set; }

    /// <summary>Whether the play scene should start on the island, at <see cref="X"/>, <see cref="Y"/> (metres).</summary>
    public static bool Walk { get; private set; }
    public static double X { get; private set; }
    public static double Y { get; private set; }

    public static void Remember(IslandWorld world)
    {
        if (ReferenceEquals(World, world)) return;
        World = world;
        Chunker = null;
    }

    /// <summary>The new campaign the explorer is choosing an island for, if any: its slot and difficulty.</summary>
    public static (int Slot, CampaignDifficulty Difficulty)? NewCampaign { get; private set; }

    /// <summary>The slot whose campaign the play scene should put back, if any.</summary>
    public static int? ResumeSlot { get; private set; }

    /// <summary>Whether to put back the slot's save-anywhere save rather than its campaign save.</summary>
    public static bool ResumeQuick { get; private set; }

    /// <summary>The slot picker's "new campaign": the explorer picks the island, and its walk starts the campaign.</summary>
    public static void ChooseIslandFor(int slot, CampaignDifficulty difficulty)
    {
        Clear();
        NewCampaign = (slot, difficulty);
    }

    /// <summary>Continue a slot's campaign (or load its save-anywhere save) in the play scene.</summary>
    public static void Resume(int slot, bool quick = false)
    {
        Clear();
        ResumeSlot = slot;
        ResumeQuick = quick;
    }

    /// <summary>Nothing asked for: the menu clears this whenever it opens. The generated island is kept.</summary>
    public static void Clear()
    {
        Walk = false;
        NewCampaign = null;
        ResumeSlot = null;
        ResumeQuick = false;
    }

    /// <summary>The chunker for an island, made once and kept while the island is.</summary>
    public static IslandChunker ChunkerFor(IslandWorld world)
    {
        Remember(world);
        return Chunker ??= new IslandChunker(world);
    }

    public static void WalkAt(IslandWorld world, double x, double y)
    {
        Remember(world);
        Chunker ??= new IslandChunker(world);
        X = x; Y = y;
        Walk = true;
    }

    /// <summary>Back to the testbed: the island is kept for the explorer, but the play scene won't start on it.</summary>
    public static void PlayTestbed() => Clear();
}
