using System.Text.Json.Nodes;
using Otherwild.Content;
using Otherwild.Sim.Actors;
using Otherwild.Sim.Core;
using Otherwild.Sim.Events;
using Otherwild.Sim.Perception;
using Otherwild.Sim.World;
using Otherwild.Sim.World.Generation;
using static Otherwild.Sim.Snapshots.SnapshotJson;
// the generator's ground; Simulation has its own member called Cover (the map's cover layer), which would hide it
using GroundCover = Otherwild.Sim.World.Generation.Cover;

namespace Otherwild.Sim;

/// <summary>
/// Resource sources (P5a): the palms, driftwood, vines, greens and reef fish placed over the island, and the salvage in
/// its rooms (<see cref="SourcePlan"/>). A survivor beside one gathers from it (<see cref="GatherAction"/>), with its tool
/// if it names one, and takes one of its batches. The natural ones grow back by the world clock, and driftwood comes
/// back with the storms, hour by hour, whether anyone is there or not (and through an intermission). Salvage, once
/// taken, is gone. What's been taken is saved and in the state hash; the island itself places them again identically.
/// </summary>
public sealed partial class Simulation
{
    /// <summary>A harvest's length when the source gives none: a minute of work.</summary>
    public const long DefaultGatherTicks = 60 * ContentTime.TicksPerActionSecond;

    /// <summary>How loud gathering is: about as loud as rummaging through a drawer.</summary>
    public const int GatherLoudness = 6;

    /// <summary>A storm hour, for driftwood: thunder at the source, or this much wind (m/s) and more.</summary>
    public const int StormWindSpeed = 12;

    private SourceLedger? _sources;

    /// <summary>Sources that aren't full and renew: the ones the hourly step looks at, by handle.</summary>
    private readonly SortedSet<int> _renewing = new();

    /// <summary>The tick renewal has been worked out to.</summary>
    private long _sourceTick;

    /// <summary>The island's resource sources, if <see cref="UseSources"/> was called.</summary>
    public SourceLedger? Sources => _sources;

    /// <summary>Someone gathered from a source: what they got, and whether some of it went on the ground (no room to carry it).</summary>
    public event Action<Actor, SourceInstance, IReadOnlyList<GatheredYield>, bool>? ResourceGathered;

    /// <summary>A source got a batch back: the palm fruited, the greens grew, a storm washed driftwood up.</summary>
    public event Action<SourceInstance>? SourceRenewed;

    /// <summary>
    /// Takes the island's sources, full, as <see cref="SourcePlan.Build"/> placed them. Once per run, before play; a
    /// snapshot puts what's been taken back over them.
    /// </summary>
    public void UseSources(SourceLedger ledger)
    {
        ArgumentNullException.ThrowIfNull(ledger);
        if (_sources is not null)
            throw new InvalidOperationException("This run already has its sources.");
        _sources = ledger;
        _renewing.Clear();
        _sourceTick = CurrentTick;
    }

    /// <summary>
    /// The map tile a source is gathered at, or null: its chunk isn't on the map now, no tile there suits it, or it's
    /// off the map. Found the first time its chunk is on the map, on the ground the island was generated with, so it is
    /// always the same tile.
    /// </summary>
    public TilePos? SpotOf(SourceInstance source)
    {
        ArgumentNullException.ThrowIfNull(source);
        Seek(source);
        if (source.Spot is not { } spot)
            return null;
        TilePos tile = FromIsland(spot.X, spot.Y);
        return Map.InBounds(tile) ? tile : null;
    }

    /// <summary>The sources whose spot is on the map now, in handle order: what the map draws and the menu offers.</summary>
    public IReadOnlyList<(SourceInstance Source, TilePos At)> SourcesOnMap()
    {
        var found = new List<(SourceInstance Source, TilePos At)>();
        if (_sources is null)
            return found;
        const int chunk = IslandChunker.ChunkSize;
        var (cx0, cy0) = SourceLedger.ChunkOf(IslandOrigin.X, IslandOrigin.Y);
        int across = (Map.Width + chunk - 1) / chunk, down = (Map.Height + chunk - 1) / chunk;
        var seen = new List<SourceInstance>();
        for (int cy = cy0; cy < cy0 + down; cy++)
            for (int cx = cx0; cx < cx0 + across; cx++)
                seen.AddRange(_sources.InChunk(cx, cy));
        foreach (SourceInstance source in seen.OrderBy(s => s.Index))
        {
            if (SpotOf(source) is { } at)
                found.Add((source, at));
        }
        return found;
    }

    /// <summary>The source gathered at a tile, or null.</summary>
    public SourceInstance? SourceAt(TilePos tile)
    {
        foreach (var (source, at) in SourcesOnMap())
            if (at == tile)
                return source;
        return null;
    }

    /// <summary>The sources an actor can reach now (its tile and the eight round it, from the ground), in handle order.</summary>
    public IReadOnlyList<SourceInstance> SourcesWithinReach(Actor actor)
    {
        ArgumentNullException.ThrowIfNull(actor);
        if (actor.OnDeck)
            return Array.Empty<SourceInstance>();
        return SourcesOnMap().Where(s => Chebyshev(s.At, actor.Position) <= 1).Select(s => s.Source).ToList();
    }

    /// <summary>Why an actor couldn't gather from a source now, or null if they could: the menu's hint and the action's refusal.</summary>
    public string? GatherRefusal(Actor actor, SourceInstance source)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(source);
        if (!HasHands(actor))
            return "it can't do that";
        if (SpotOf(source) is not { } at || actor.OnDeck || Chebyshev(at, actor.Position) > 1)
            return $"you can't reach the {source.Called} from here";
        if (source.Batches <= 0)
            return source.Finite ? $"there's nothing left worth taking from the {source.Called}" : $"the {source.Called} has been picked clean for now";
        if (source.Kind.RequiredTool is { } tool && !actor.Inventory.Has(tool))
            return $"you need {(Catalog.Find(tool)?.WithArticle ?? tool.Value)} for that";
        if (source.Kind.RequiredTool is { } needed && UsableTool(actor, needed) is null)
            return $"your {Catalog.Of(needed).Name} is broken";
        return null;
    }

    /// <summary>How long gathering from a source takes this actor, in ticks: the source's time, slowed by hands that aren't working well.</summary>
    public long GatherTicks(Actor actor, SourceInstance source)
    {
        long ticks = source.Kind.DurationTicks > 0 ? source.Kind.DurationTicks : DefaultGatherTicks;
        return Math.Max(1, ticks * NeedEffectsOf(actor).HandsPercent / 100);
    }

    // ---------- gathering ----------

    private int Gather(Actor actor, int index)
    {
        if (!HasHands(actor))
            return Bump(actor, "it can't do that");
        if (_sources?.At(index) is not { } source)
            return Refuse(actor, "there's nothing to gather there");
        if (GatherRefusal(actor, source) is { } why)
            return Refuse(actor, why);
        // a worn tool may fail or break first (P5c), and then nothing is taken
        Item? tool = source.Kind.RequiredTool is { } toolKind ? UsableTool(actor, toolKind) : null;
        if (tool is not null && GearRefusal(actor, tool) is { } failed)
            return Refuse(actor, failed);
        TilePos at = SpotOf(source)!.Value;

        // what this harvest gives: each line rolled from the source's own stream, so a save and reload gives the same
        Rng roll = Rng.Fork($"sources:{source.Id}:{source.Harvests}");
        var harvest = new List<GatheredYield>();
        foreach (YieldRange line in source.Kind.Yields)
        {
            int count = roll.NextInt(line.Min, line.Max + 1);
            if (count > 0)
                harvest.Add(new GatheredYield(line.Item, count));
        }
        if (harvest.Count == 0)
            harvest.Add(new GatheredYield(source.Kind.Yields[0].Item, Math.Max(1, source.Kind.Yields[0].Min))); // never empty-handed

        source.Batches--;
        source.Harvests++;
        if (source.Renews && !source.StormDriven && source.RenewDue == 0)
            source.RenewDue = CurrentTick + source.Kind.RenewEveryGameHours * WorldClock.TicksPerGameHour;
        if (source.Renews)
            _renewing.Add(source.Index);

        bool dropped = false;
        foreach (GatheredYield got in harvest)
        {
            foreach (Item item in MakeYield(got))
            {
                if (!GiveItem(actor, item))
                {
                    PlaceItem(item, actor.Position);
                    dropped = true;
                }
            }
        }

        if (at != actor.Position)
            actor.Facing = Directions.FromDelta(at.X - actor.Position.X, at.Y - actor.Position.Y);
        if (tool is not null)
            WearGear(actor, tool, ConditionRules.ActionOf(tool.Kind));
        EmitNoise(actor.Position, GatherLoudness, NoiseKinds.Rummaging, actor.Id);
        Emit(new ResourceGatheredPayload(actor, source, harvest, dropped));
        return (int)Math.Min(int.MaxValue, GatherTicks(actor, source));
    }

    /// <summary>A harvest's items of one kind: stacks as full as the kind allows, or one item each.</summary>
    private IEnumerable<Item> MakeYield(GatheredYield got)
    {
        ItemDef def = Catalog.Of(got.Kind);
        int left = got.Count;
        while (left > 0)
        {
            int amount = def.Stacks ? Math.Min(left, Math.Max(1, def.MaxAmount)) : 1;
            yield return CreateItem(got.Kind, def.Stacks ? amount : null);
            left -= amount;
        }
    }

    // ---------- renewal ----------

    /// <summary>
    /// Works renewal out to now, an hour at a time (on the hour, from the run's start): every source that isn't full and
    /// renews takes its hour (<see cref="RenewHour"/>), by the weather at its anchor for storm-driven ones.
    /// </summary>
    private void AdvanceSources()
    {
        if (_sources is null || CurrentTick <= _sourceTick)
            return;
        long from = _sourceTick;
        _sourceTick = CurrentTick;
        if (_renewing.Count == 0)
            return;
        const long hour = WorldClock.TicksPerGameHour;
        for (long b = (Math.Max(0, from) / hour + 1) * hour; b <= CurrentTick && _renewing.Count > 0; b += hour)
        {
            foreach (int index in _renewing.ToList())
            {
                SourceInstance source = _sources.All[index];
                bool storm = source.StormDriven && StormAt(source, b);
                if (RenewHour(source, b, storm))
                    Emit(new SourceRenewedPayload(source));
                if (source.Full)
                    _renewing.Remove(index);
            }
        }
    }

    /// <summary>Whether it's stormy at a source at a tick: thunder there, or a strong wind. Calm without a weather source.</summary>
    private bool StormAt(SourceInstance source, long tick)
    {
        if (WeatherSource is null)
            return Weather.Settings.Storm || Weather.Settings.WindSpeed >= StormWindSpeed;
        WeatherSettings w = WeatherSource.At((long)source.AnchorX, (long)source.AnchorY, GameMinute(tick));
        return w.Storm || w.WindSpeed >= StormWindSpeed;
    }

    /// <summary>
    /// One hour of a source's renewal, ending at <paramref name="tick"/>: a clock-driven source gets a batch back once
    /// its time has come (and the next is due an interval later, while it isn't full); a storm-driven one counts the hour
    /// if <paramref name="storm"/>, and gets a batch back for every interval's worth of storm hours. Returns whether a
    /// batch came back. The rule on its own, for the tests; the sim applies it to its own sources hour by hour.
    /// </summary>
    public static bool RenewHour(SourceInstance source, long tick, bool storm)
    {
        if (!source.Renews || source.Full)
            return false;
        if (source.StormDriven)
        {
            if (!storm)
                return false;
            source.StormMinutes += 60;
            if (source.StormMinutes < source.Kind.RenewEveryGameHours * 60)
                return false;
            source.StormMinutes = 0;
            source.Batches++;
            return true;
        }
        if (source.RenewDue == 0 || tick < source.RenewDue)
            return false;
        source.Batches++;
        source.RenewDue = source.Full ? 0 : source.RenewDue + source.Kind.RenewEveryGameHours * WorldClock.TicksPerGameHour;
        return true;
    }

    // ---------- spots ----------

    /// <summary>Finds a source's spot the first time its chunk is wholly on the island window's map.</summary>
    private void Seek(SourceInstance source)
    {
        if (source.SpotSought || Session.Island is not { } window || !ReferenceEquals(window.Map, Map))
            return;
        const int chunk = IslandChunker.ChunkSize;
        var (cx, cy) = SourceLedger.ChunkOf(source.AnchorX, source.AnchorY);
        var corner = new TilePos(cx * chunk - window.OriginX, cy * chunk - window.OriginY);
        if (!Map.InBounds(corner) || !Map.InBounds(new TilePos(corner.X + chunk - 1, corner.Y + chunk - 1)))
            return;
        source.SpotSought = true;
        source.Spot = FindSpot(window, corner, source);
    }

    /// <summary>
    /// The tile of a chunk nearest a source's anchor whose generated ground suits it (ties to the first in reading order),
    /// in island metres; null if none does. Reads the generator's ground, not the map as play has changed it, so it is
    /// the same however and whenever the chunk is loaded. A beach source (driftwood) takes the nearest beach tile the
    /// tide never covers, if the chunk has one, so it isn't awash at high water (A26; the water layer is the
    /// generator's too); otherwise the nearest beach tile.
    /// </summary>
    private static (long X, long Y)? FindSpot(IslandWindow window, TilePos corner, SourceInstance source)
    {
        if (source.Terrain == SourceTerrain.Beach && NearestSpot(window, corner, source, aboveTide: true) is { } dry)
            return dry;
        return NearestSpot(window, corner, source, aboveTide: false);
    }

    private static (long X, long Y)? NearestSpot(IslandWindow window, TilePos corner, SourceInstance source, bool aboveTide)
    {
        const int chunk = IslandChunker.ChunkSize;
        (long X, long Y)? best = null;
        double bestD = double.MaxValue;
        for (int y = 0; y < chunk; y++)
        {
            for (int x = 0; x < chunk; x++)
            {
                var tile = new TilePos(corner.X + x, corner.Y + y);
                if (!Suits(window, corner, tile, source.Terrain))
                    continue;
                if (aboveTide && window.Map.Water[tile].Kind == WaterKind.Sea)
                    continue;
                long ix = window.OriginX + tile.X, iy = window.OriginY + tile.Y;
                double d = (ix + 0.5 - source.AnchorX) * (ix + 0.5 - source.AnchorX) + (iy + 0.5 - source.AnchorY) * (iy + 0.5 - source.AnchorY);
                if (d < bestD)
                {
                    bestD = d;
                    best = (ix, iy);
                }
            }
        }
        return best;
    }

    /// <summary>Whether a tile's generated ground suits a terrain: reef shallows must be next to dry ground in the same chunk.</summary>
    private static bool Suits(IslandWindow window, TilePos corner, TilePos tile, SourceTerrain terrain)
    {
        GroundCover ground = window.GroundAt(tile);
        switch (terrain)
        {
            case SourceTerrain.ShorelineGrove:
                return ground is GroundCover.Beach or GroundCover.Grass or GroundCover.Scrub or GroundCover.TallGrass or GroundCover.Sparse;
            case SourceTerrain.Beach:
                return ground == GroundCover.Beach;
            case SourceTerrain.ForestEdge:
                return ground is GroundCover.Dense or GroundCover.Sparse or GroundCover.Fern or GroundCover.Cloud;
            case SourceTerrain.ForestMargin:
                return ground is GroundCover.Grass or GroundCover.TallGrass or GroundCover.Fern or GroundCover.Sparse or GroundCover.Scrub;
            case SourceTerrain.DryWoodland:
                return ground is GroundCover.Sparse or GroundCover.Scrub or GroundCover.Dense;
            case SourceTerrain.ReefShallows:
                if (ground is not (GroundCover.Shallow or GroundCover.Reef))
                    return false;
                const int chunk = IslandChunker.ChunkSize;
                foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                {
                    int x = tile.X + dx, y = tile.Y + dy;
                    if (x < corner.X || y < corner.Y || x >= corner.X + chunk || y >= corner.Y + chunk)
                        continue;
                    if (window.GroundAt(new TilePos(x, y)) is not (GroundCover.Deep or GroundCover.Shallow or GroundCover.River or GroundCover.Lake or GroundCover.Reef))
                        return true;
                }
                return false;
            default:
                return false;
        }
    }

    // ---------- saving ----------

    /// <summary>The sources play has changed, by ID, and the tick renewal is worked out to.</summary>
    private JsonObject? SaveSources()
    {
        if (_sources is null)
            return null;
        return new JsonObject
        {
            ["tick"] = _sourceTick,
            ["changed"] = new JsonArray(_sources.All.Where(s => s.Changed).OrderBy(s => s.Id, StringComparer.Ordinal)
                .Select(s => (JsonNode?)new JsonObject
                {
                    ["id"] = s.Id, ["batches"] = s.Batches, ["harvests"] = s.Harvests, ["renewDue"] = s.RenewDue, ["storm"] = s.StormMinutes,
                }).ToArray()),
        };
    }

    /// <summary>Puts back what's been taken from the sources (none saved: nothing has).</summary>
    private void LoadSources(JsonObject? o)
    {
        _renewing.Clear();
        if (_sources is null)
        {
            if (o is not null)
                throw Bad("sources are saved, but this run has none");
            return;
        }
        if (o is null)
        {
            _sourceTick = CurrentTick;
            return;
        }
        _sourceTick = Val<long>(o, "tick");
        foreach (JsonNode? node in Arr(o, "changed"))
        {
            JsonObject s = Obj(node, "a source");
            string id = Val<string>(s, "id");
            SourceInstance source = _sources.Find(id) ?? throw Bad($"there's no source {id} on this island");
            int batches = Val<int>(s, "batches");
            if (batches < 0 || batches > source.Kind.MaxBatches)
                throw Bad($"source {id} has {batches} batches, more than it can hold");
            source.Batches = batches;
            source.Harvests = Val<int>(s, "harvests");
            source.RenewDue = Val<long>(s, "renewDue");
            source.StormMinutes = Val<int>(s, "storm");
            if (source.Renews && !source.Full)
                _renewing.Add(source.Index);
        }
    }

    /// <summary>What play has done to the sources, for the state hash: nothing is added while they're all as the island made them.</summary>
    private void AddSourcesTo(StateHasher hasher)
    {
        if (_sources is null)
            return;
        foreach (SourceInstance s in _sources.All)
        {
            if (s.Changed)
                hasher.Add(s.Id).Add(s.Batches).Add(s.Harvests).Add(s.RenewDue).Add(s.StormMinutes);
        }
    }
}
