using Otherwild.Content;
using Otherwild.Sim.Actors;
using Otherwild.Sim.World.Generation;

namespace Otherwild.Sim.World;

/// <summary>
/// A place a station recipe is worked (P5b): a fire pit (cooking and boiling) or a bench room at the coastal
/// service yard (salvage and repair). <see cref="Key"/> names the station instance: <c>pit:&lt;x&gt;:&lt;y&gt;</c> in
/// island metres, or <c>room:&lt;id&gt;</c> by the island's room index, both the same every time the island is made.
/// </summary>
/// <param name="Kind">The station definition it is (<c>otherwild:STN-COOK</c>).</param>
/// <param name="Key">The station instance: one job at a time is worked there.</param>
/// <param name="Name">How a sentence names it: "the fire pit", "the electrical bench".</param>
/// <param name="Pit">The fire pit, for a cooking station.</param>
/// <param name="Room">The room, for a bench.</param>
public sealed record StationPlace(ContentId Kind, string Key, string Name, FirePit? Pit, IndexedRoom? Room);

/// <summary>
/// A timed job at a station (P5b): a recipe started there, worked on the world clock, and left there when it's done
/// until someone collects it. Its inputs were used up when it started; the tools it needs (and the item it works on in
/// place: the container of water being boiled, the gear being repaired) wait with it and come back with what it made,
/// or when it's cancelled with the inputs.
/// Its ID is <c>jobs:&lt;station&gt;:&lt;start tick&gt;</c>, and its start, completion and cancelling each settle once
/// under that ID (<see cref="WorldSession.CommitOnce"/>).
/// </summary>
public sealed class StationJob
{
    internal StationJob(string station, RecipeDefinition recipe, int workerId, long startTick, long needTicks)
    {
        Station = station;
        Recipe = recipe;
        WorkerId = workerId;
        StartTick = startTick;
        NeedTicks = needTicks;
        LastTick = startTick;
    }

    /// <summary>The job's durable ID: <c>jobs:&lt;station&gt;:&lt;start tick&gt;</c>.</summary>
    public string Id => JobId(Station, StartTick);

    /// <summary>The station instance it's worked at (<see cref="StationPlace.Key"/>).</summary>
    public string Station { get; }

    public RecipeDefinition Recipe { get; }

    /// <summary>The actor who started it.</summary>
    public int WorkerId { get; }

    public long StartTick { get; }

    /// <summary>How much work it needs, in ticks: the recipe's time, slowed by the starter's hands.</summary>
    public long NeedTicks { get; }

    /// <summary>The work done so far, in ticks: time at a bench, time over a burning fire at a pit.</summary>
    public long DoneTicks { get; internal set; }

    /// <summary>Up to when a bench job's work has been counted.</summary>
    internal long LastTick { get; set; }

    /// <summary>Finished: what it made waits at the station.</summary>
    public bool Done { get; internal set; }

    /// <summary>The water it took at the start, ml (poured back if it's cancelled).</summary>
    public int WaterMl { get; internal set; }

    /// <summary>
    /// How much of <see cref="WaterMl"/> was untreated (step 2.3: a recipe that takes any water takes untreated first). A
    /// cancel pours it back only where the water is untreated already, or into an empty container.
    /// </summary>
    public int UntreatedWaterMl { get; internal set; }

    /// <summary>The tools it uses, waiting with it.</summary>
    internal List<Item> Tools { get; } = new();

    /// <summary>
    /// The item the job works on in place, the same instance back when it's done: the container of water being boiled
    /// (<c>process.boil</c>) or the gear being repaired (<c>process.repair</c>, P5c). Null for a job that makes things.
    /// </summary>
    public Item? Target { get; internal set; }

    /// <summary>The container whose water is boiling (<c>process.boil</c>), or null.</summary>
    public Item? Boiling => Recipe.Handler == Simulation.BoilHandler ? Target : null;

    /// <summary>The gear being repaired (<c>process.repair</c>), or null.</summary>
    public Item? Repairing => Recipe.Handler == Simulation.RepairHandler ? Target : null;

    /// <summary>The band the gear being repaired was in when the job started (Good for any other job).</summary>
    public ConditionBand RepairFrom { get; internal set; }

    /// <summary>What it made, waiting to be collected.</summary>
    internal List<Item> Made { get; } = new();

    /// <summary>The tools waiting with it.</summary>
    public IReadOnlyList<Item> ToolsHeld => Tools;

    /// <summary>What it made, once done.</summary>
    public IReadOnlyList<Item> Output => Made;

    /// <summary>How far along it is, 0–100.</summary>
    public int Percent => NeedTicks <= 0 ? 100 : (int)Math.Min(100, DoneTicks * 100 / NeedTicks);

    /// <summary>The work still to do, in ticks.</summary>
    public long TicksLeft => Math.Max(0, NeedTicks - DoneTicks);

    /// <summary>Whether it needs a fire burning to move on.</summary>
    public bool NeedsHeat => Recipe.Heat != "none";

    public static string JobId(string station, long startTick) => $"jobs:{station}:{startTick}";
}

/// <summary>Where station recipes are worked, and how long starting, collecting and cancelling take. First guesses for tuning.</summary>
public static class StationRules
{
    /// <summary>Cooking and boiling: at a fire pit, over its fire.</summary>
    public static readonly ContentId Cook = new("otherwild:STN-COOK");

    /// <summary>Taking parts out of old electronics.</summary>
    public static readonly ContentId Salvage = new("otherwild:STN-SALVAGE");

    /// <summary>Electrical work: tape, contacts, repairs (P5c).</summary>
    public static readonly ContentId Repair = new("otherwild:STN-REPAIR");

    /// <summary>
    /// The benches: a station worked in the rooms of this name at facilities of this kind. The coastal service yard's
    /// workshop for now. A C# table until stations are placed by content (P11).
    /// </summary>
    public static readonly IReadOnlyList<(ContentId Station, string Room, string SiteKind)> Benches =
    [
        (Salvage, "Workshop floor", "yard"),
        (Repair, "Electrical bench", "yard"),
    ];

    /// <summary>Setting a job going: laying out the work, the pot on the fire.</summary>
    public const int StartTicks = 500;

    /// <summary>Taking what a job made, and the tools, back.</summary>
    public const int CollectTicks = 300;

    /// <summary>Stopping a job and taking everything back.</summary>
    public const int CancelTicks = 300;

    /// <summary>The bench a room is, or null.</summary>
    public static ContentId? BenchIn(IndexedRoom room)
    {
        ArgumentNullException.ThrowIfNull(room);
        foreach (var (station, name, kind) in Benches)
            if (room.Name == name && room.Kind == kind)
                return station;
        return null;
    }
}
