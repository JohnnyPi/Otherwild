using System.Text.Json.Nodes;
using Otherwild.Content;
using Otherwild.Sim.Actors;
using Otherwild.Sim.Core;
using Otherwild.Sim.Events;
using Otherwild.Sim.Perception;
using Otherwild.Sim.World;
using static Otherwild.Sim.Snapshots.SnapshotJson;

namespace Otherwild.Sim;

/// <summary>
/// Fire pits (P5b): dig one in earth or sand beside you (in sparse jungle with a machete or a shovel), lay wood (and
/// tinder) in it, and light it with a match, a lighter, a flare or a torch, as you would anything else. The fire in it
/// is an ordinary fire: it lights the night, smokes, frightens animals, burns whoever stands in it, dies in heavy rain,
/// and lights a torch held to it. The pit only holds it: no heat passes to the ground around, and it burns the wood
/// laid in it, never the tile. It burns down as the wood goes, and you feed it more. A torch lit from it carries fire
/// anywhere, as any torch does.
/// </summary>
public sealed partial class Simulation
{
    /// <summary>Every pit dug this run, by its place in island metres.</summary>
    private readonly SortedDictionary<(long X, long Y), FirePit> _pits = new();

    /// <summary>Every fire pit dug this run, in island order (row by row).</summary>
    public IEnumerable<FirePit> Pits => _pits.Values;

    /// <summary>Someone dug a fire pit.</summary>
    public event Action<Actor, FirePit>? FirePitDug;

    /// <summary>Someone laid fuel in a fire pit; <c>burning</c> if it went on a fire already lit.</summary>
    public event Action<Actor, FirePit, ContentId, bool>? FirePitFed;

    /// <summary>The fire pit on a map tile, or null.</summary>
    public FirePit? PitAt(TilePos p) => Map.InBounds(p) && _pits.TryGetValue(ToIsland(p), out FirePit? pit) ? pit : null;

    /// <summary>The map tile a pit is on, or null if it's off the map now.</summary>
    public TilePos? TileOf(FirePit pit)
    {
        ArgumentNullException.ThrowIfNull(pit);
        TilePos p = FromIsland(pit.X, pit.Y);
        return Map.InBounds(p) ? p : null;
    }

    /// <summary>The fuel in a pit, in fire steps: what's burning if it's lit, what's laid if it's cold.</summary>
    public int FuelIn(FirePit pit) => TileOf(pit) is { } p && FireAt(p) is { } fire ? fire.FuelSteps : pit.Fuel;

    /// <summary>Why an actor couldn't dig a pit on a tile (its own or one beside it) now, or null if they could.</summary>
    public string? DigRefusal(Actor actor, TilePos tile)
    {
        ArgumentNullException.ThrowIfNull(actor);
        if (!HasHands(actor))
            return "it can't do that";
        if (actor.OnDeck || !Map.InBounds(tile) || Chebyshev(tile, actor.Position) > 1)
            return "you can't dig there from here";
        if (PitAt(tile) is not null)
            return "there's a fire pit there already";
        if (FireAt(tile) is not null)
            return "it's burning";
        if (Map.IsIndoor(tile))
            return "not indoors";
        if (PitRules.ClearableWithTool(Cover[tile]))
        {
            if (PitRules.ClearingTools.Any(t => UsableTool(actor, t) is not null))
                return null;
            return PitRules.ClearingTools.Any(actor.Inventory.Has)
                ? $"your {(actor.Inventory.Has(PitRules.Shovel) ? "shovel" : "machete")} is broken"
                : $"you need a machete or a shovel to clear the {Covers.Get(Cover[tile]).Name}";
        }
        if (!PitRules.Diggable(Cover[tile]))
            return $"you can't dig a pit in {Covers.Get(Cover[tile]).Name}";
        return null;
    }

    /// <summary>
    /// How long digging a pit on a tile takes an actor, in ticks: a minute of action time, half that with a shovel, half a
    /// minute more to clear sparse jungle first; slowed by hands that aren't working well.
    /// </summary>
    public long DigTicks(Actor actor, TilePos tile)
    {
        ArgumentNullException.ThrowIfNull(actor);
        long ticks = UsableTool(actor, PitRules.Shovel) is not null ? PitRules.DigTicks * PitRules.ShovelPercent / 100 : PitRules.DigTicks;
        if (Map.InBounds(tile) && PitRules.ClearableWithTool(Cover[tile]))
            ticks += PitRules.ClearTicks;
        return Math.Max(1, ticks * NeedEffectsOf(actor).HandsPercent / 100);
    }

    /// <summary>Why an actor couldn't lay this carried item in the pit on a tile now, or null if they could.</summary>
    public string? FeedRefusal(Actor actor, Item item, TilePos tile)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(item);
        if (!HasHands(actor))
            return "it can't do that";
        if (PitAt(tile) is not { } pit)
            return "there's no fire pit there";
        if (actor.OnDeck || Chebyshev(tile, actor.Position) > 1)
            return "you can't reach the fire pit from here";
        if (PitRules.FuelOf(item.Kind) is null)
            return $"the {item.Def.Name} won't do in a fire";
        if (FuelIn(pit) >= PitRules.MaxFuel)
            return "the pit is full";
        return null;
    }

    /// <summary>Digs a pit: on your own tile, or the one beside you in a direction.</summary>
    private int DigPit(Actor actor, Direction? direction)
    {
        TilePos tile = direction is { } d ? actor.Position.Offset(d) : actor.Position;
        if (DigRefusal(actor, tile) is { } why)
            return Refuse(actor, why);
        // the tool that does the work (a shovel; or a machete clearing jungle) may fail or break first (P5c)
        CoverType ground = Cover[tile];
        Item? tool = UsableTool(actor, PitRules.Shovel);
        bool clearing = PitRules.ClearableWithTool(ground);
        if (tool is null && clearing)
            tool = PitRules.ClearingTools.Select(t => UsableTool(actor, t)).FirstOrDefault(t => t is not null);
        if (tool is not null && GearRefusal(actor, tool) is { } failed)
            return Refuse(actor, failed);
        int ticks = (int)DigTicks(actor, tile); // before the pit is there: the ground it's dug in
        if (tool is not null)
            WearGear(actor, tool, tool.Kind == PitRules.Shovel ? WearAction.Dig : WearAction.Cut, ConditionRules.DigAgainstPercent(ground));
        var (x, y) = ToIsland(tile);
        var pit = new FirePit(x, y);
        _pits[(x, y)] = pit;
        if (direction is { } facing)
            actor.Facing = facing;
        actor.LastMovedTick = CurrentTick;
        EmitNoise(actor.Position, PitRules.DigLoudness, NoiseKinds.Rummaging, actor.Id);
        Emit(new FirePitDugPayload(actor, pit));
        return ticks;
    }

    /// <summary>
    /// Lays one piece of a carried fuel in the pit on your tile or beside you: on the fire if it's lit (it burns on
    /// longer), with the cold wood if it isn't. Tinder laid in a cold pit lets a match or a lighter catch it.
    /// </summary>
    private int FeedPit(Actor actor, int itemId, Direction? direction)
    {
        TilePos tile = direction is { } d ? actor.Position.Offset(d) : actor.Position;
        if (actor.Inventory.Find(itemId) is not { } item)
            return Refuse(actor, "you don't have that");
        if (FeedRefusal(actor, item, tile) is { } why)
            return Refuse(actor, why);
        FirePit pit = PitAt(tile)!;
        var (steps, tinder) = PitRules.FuelOf(item.Kind)!.Value;
        ContentId kind = item.Kind;
        actor.Inventory.Use(kind);
        int room = PitRules.MaxFuel - FuelIn(pit);
        int added = Math.Min(steps, room);
        Fire? fire = FireAt(tile);
        if (fire is not null)
            fire.FuelSteps += added;
        else
        {
            pit.Fuel += added;
            if (tinder)
                pit.Tinder = true;
        }
        if (direction is { } facing)
            actor.Facing = facing;
        actor.LastMovedTick = CurrentTick;
        Emit(new FirePitFedPayload(actor, pit, kind, fire is not null));
        return Math.Max(1, PitRules.FeedTicks * NeedEffectsOf(actor).HandsPercent / 100);
    }

    /// <summary>How readily a cold pit's wood would catch now: tinder or bare wood, less the wet it has taken up; 0 with nothing laid.</summary>
    private int PitBurnable(FirePit pit, TilePos p)
    {
        if (pit.Fuel <= 0)
            return 0;
        int dry = pit.Tinder ? PitRules.TinderBurnable : PitRules.WoodBurnable;
        return Math.Max(0, dry - WetnessAt(p) * PitRules.SoakPercent / 100);
    }

    /// <summary>The fire a pit's wood makes when it catches: as hot as a cooking fire gets, burning what was laid.</summary>
    private static Fire KindlePit(FirePit pit, TilePos p, bool fuelled)
    {
        var fire = new Fire(p,
            fuelled ? 100 : FireRules.StartIntensity,
            pit.Fuel + (fuelled ? FireRules.FuelSteps : 0),
            fuelled ? 100 : PitRules.MaxIntensity);
        pit.Fuel = 0;
        pit.Tinder = false;
        return fire;
    }

    /// <summary>Whether a fire burns on an actor's tile or one beside it (from the ground): a torch held to it lights.</summary>
    public bool FireWithinReach(Actor actor)
    {
        ArgumentNullException.ThrowIfNull(actor);
        if (actor.OnDeck)
            return false;
        for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
                if (FireAt(new TilePos(actor.Position.X + dx, actor.Position.Y + dy)) is not null)
                    return true;
        return false;
    }

    // ---------- saving ----------

    private JsonArray SavePits() =>
        new(_pits.Values.Select(p => (JsonNode?)new JsonObject { ["x"] = p.X, ["y"] = p.Y, ["fuel"] = p.Fuel, ["tinder"] = p.Tinder }).ToArray());

    /// <summary>Puts back the pits dug (a save from before pits existed has none).</summary>
    private void LoadPits(JsonArray? pits)
    {
        _pits.Clear();
        if (pits is null)
            return;
        foreach (JsonNode? node in pits)
        {
            JsonObject o = Obj(node, "a fire pit");
            long x = Val<long>(o, "x"), y = Val<long>(o, "y");
            int fuel = Val<int>(o, "fuel");
            if (fuel < 0 || fuel > PitRules.MaxFuel)
                throw Bad($"the fire pit at {x}, {y} holds {fuel} steps of fuel");
            if (!_pits.TryAdd((x, y), new FirePit(x, y) { Fuel = fuel, Tinder = Val<bool>(o, "tinder") }))
                throw Bad($"two fire pits at {x}, {y}");
        }
    }

    /// <summary>The pits, for the state hash: nothing is added while none has been dug, so runs without pits keep their hashes.</summary>
    private void AddPitsTo(StateHasher hasher)
    {
        if (_pits.Count == 0)
            return;
        hasher.Add(_pits.Count);
        foreach (FirePit pit in _pits.Values)
            hasher.Add(pit.X).Add(pit.Y).Add(pit.Fuel).Add(pit.Tinder ? 1 : 0);
    }
}
