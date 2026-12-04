using Otherwild.Content;

namespace Otherwild.Sim.World;

/// <summary>What ground a resource source belongs on (P5a). Append only: saves don't hold it, but tests name it.</summary>
public enum SourceTerrain : byte
{
    /// <summary>A room: a lab's dead equipment, a store's old cargo. Its spot is fixed by the room's plan.</summary>
    Indoor,
    /// <summary>Palms on the beach and the grass behind it.</summary>
    ShorelineGrove,
    /// <summary>The sand itself: driftwood along the tide line.</summary>
    Beach,
    /// <summary>Jungle and rainforest where they meet open ground: vines.</summary>
    ForestEdge,
    /// <summary>Open woodland where it meets grass or scrub: greens.</summary>
    ForestMargin,
    /// <summary>Reef shallows you can wade from the shore: fish.</summary>
    ReefShallows,
    /// <summary>Open woodland and dry scrub anywhere inland: deadfall and dry tinder (D2b).</summary>
    DryWoodland,
}

/// <summary>
/// One placed resource source (contracts §2, a <c>SourceInstance</c>; P5a): what it is, where it is, and its stock. Its
/// <see cref="Id"/> is a <c>WorldInstanceId</c>, the same every time the island is generated. Its place on the 1 m map
/// (<see cref="Spot"/>) is found on the island's own ground, never the map as it has since been changed, when the
/// chunk it lies in is first loaded, so it is the same however the window comes to it. The stock is what play
/// changes, and only that is saved.
/// </summary>
public sealed class SourceInstance
{
    internal SourceInstance(int index, string id, ResourceSourceDefinition kind, SourceTerrain terrain, double x, double y,
        (long X, long Y)? fixedSpot)
    {
        Index = index;
        Id = id;
        Kind = kind;
        Terrain = terrain;
        AnchorX = x;
        AnchorY = y;
        Spot = fixedSpot;
        SpotSought = fixedSpot is not null;
        Batches = kind.MaxBatches;
    }

    /// <summary>Its place in the ledger: the handle actions use. Never saved; the <see cref="Id"/> is.</summary>
    public int Index { get; }

    /// <summary>Its <c>WorldInstanceId</c> (<c>wi:0000000c:g2:source.SRC-004:3</c>).</summary>
    public string Id { get; }

    public ResourceSourceDefinition Kind { get; }

    public SourceTerrain Terrain { get; }

    /// <summary>Where the plan put it, in island metres: its spot is the nearest fitting tile to this in its chunk.</summary>
    public double AnchorX { get; }

    public double AnchorY { get; }

    /// <summary>The 1 m tile it's gathered at, in island metres: null until its chunk has been looked at, and for good if no tile there fits.</summary>
    public (long X, long Y)? Spot { get; internal set; }

    /// <summary>Whether its chunk has been looked at for a spot (indoor sources come with theirs).</summary>
    internal bool SpotSought { get; set; }

    /// <summary>Harvests it can give now, 0 to <see cref="ResourceSourceDefinition.MaxBatches"/>.</summary>
    public int Batches { get; internal set; }

    /// <summary>How many times it has been harvested: it picks each harvest's yield (stream <c>sources:&lt;Id&gt;:&lt;n&gt;</c>).</summary>
    public int Harvests { get; internal set; }

    /// <summary>For renewal on the world clock: the tick from which its next batch comes back, or 0 when none is due.</summary>
    public long RenewDue { get; internal set; }

    /// <summary>For renewal by storms: the minutes of storm counted toward its next batch.</summary>
    public int StormMinutes { get; internal set; }

    public string Name => Kind.Name;

    /// <summary>Its name as a sentence says it: "the vine thicket" (the catalog's names are in title case).</summary>
    public string Called => Kind.Name.ToLowerInvariant();

    /// <summary>A finite source: once empty, nothing restocks it.</summary>
    public bool Finite => Kind.RenewalMode == "finite";

    /// <summary>Whether anything in the sim gives it batches back (a renewal event with an interval).</summary>
    public bool Renews => Kind.RenewalMode == "world_event" && Kind.RenewEveryGameHours > 0 && Kind.RenewalEvent is not null;

    /// <summary>Renewed by storms (a <c>weather.*</c> event) rather than the world clock (<c>ecology.*</c>).</summary>
    public bool StormDriven => Renews && Kind.RenewalEvent!.StartsWith("weather.", StringComparison.Ordinal);

    public bool Full => Batches >= Kind.MaxBatches;

    /// <summary>Whether play has changed it from how the island starts: only these are saved.</summary>
    internal bool Changed => Batches != Kind.MaxBatches || Harvests != 0 || RenewDue != 0 || StormMinutes != 0;

    public override string ToString() => $"{Name} ({Id})";
}

/// <summary>
/// Every resource source on the island (P5a), from <see cref="Generation.SourcePlan"/>: by handle, by
/// <c>WorldInstanceId</c>, and by the 64 m chunk each lies in (so the map only looks at those it shows).
/// </summary>
public sealed class SourceLedger
{
    private readonly List<SourceInstance> _all = new();
    private readonly Dictionary<string, SourceInstance> _byId = new(StringComparer.Ordinal);
    private readonly Dictionary<(int Cx, int Cy), List<SourceInstance>> _byChunk = new();

    public IReadOnlyList<SourceInstance> All => _all;

    public int Count => _all.Count;

    /// <summary>The source with this handle, or null.</summary>
    public SourceInstance? At(int index) => index >= 0 && index < _all.Count ? _all[index] : null;

    /// <summary>The source with this <c>WorldInstanceId</c>, or null.</summary>
    public SourceInstance? Find(string id) => _byId.GetValueOrDefault(id);

    /// <summary>The sources whose anchor lies in this chunk (64 m squares from the island's corner).</summary>
    public IReadOnlyList<SourceInstance> InChunk(int cx, int cy) =>
        _byChunk.TryGetValue((cx, cy), out var list) ? list : (IReadOnlyList<SourceInstance>)Array.Empty<SourceInstance>();

    /// <summary>The chunk an island point lies in.</summary>
    public static (int Cx, int Cy) ChunkOf(double x, double y) =>
        ((int)Math.Floor(x / Generation.IslandChunker.ChunkSize), (int)Math.Floor(y / Generation.IslandChunker.ChunkSize));

    /// <summary>Adds a placed source, in placement order. Its ID must be new.</summary>
    internal SourceInstance Add(string id, ResourceSourceDefinition kind, SourceTerrain terrain, double x, double y, (long X, long Y)? fixedSpot)
    {
        if (_byId.ContainsKey(id))
            throw new InvalidOperationException($"Two sources with the ID {id}.");
        var source = new SourceInstance(_all.Count, id, kind, terrain, x, y, fixedSpot);
        _all.Add(source);
        _byId[id] = source;
        var chunk = ChunkOf(x, y);
        if (!_byChunk.TryGetValue(chunk, out var list))
            _byChunk[chunk] = list = new List<SourceInstance>();
        list.Add(source);
        return source;
    }
}

/// <summary>Some of one kind of item a harvest gave (P5a).</summary>
public readonly record struct GatheredYield(ContentId Kind, int Count);
