using Otherwild.Content;
using Otherwild.Sim.Actors;
using Otherwild.Sim.Perception;
using Otherwild.Sim.World;

namespace Otherwild.Sim.DemoMode;

/// <summary>A resource source the bot has seen: where it's gathered (island metres), what it is, and until when it thinks it's picked clean.</summary>
internal sealed class KnownSource
{
    public KnownSource(int index, string name, ContentId? tool, IReadOnlyList<ContentId> yields, long x, long y)
    {
        Index = index;
        Name = name;
        Tool = tool;
        Yields = yields;
        X = x;
        Y = y;
    }

    /// <summary>Its handle in <c>Simulation.Sources</c>.</summary>
    public int Index { get; }

    /// <summary>"coconut palm stand".</summary>
    public string Name { get; }

    /// <summary>The tool gathering needs, if any.</summary>
    public ContentId? Tool { get; }

    /// <summary>What a harvest can give.</summary>
    public IReadOnlyList<ContentId> Yields { get; }

    public long X { get; }

    public long Y { get; }

    /// <summary>Until this tick it counts as picked clean (it found out by trying).</summary>
    public long EmptyUntil { get; set; }
}

/// <summary>
/// The places the bot has seen with its own eyes (D2): fresh water, resource sources and fire pits, kept in island metres
/// so they outlast the window. A survey looks round every few tiles walked (or every couple of game minutes): a place
/// counts as seen when the survivor would see something of its height there (a sight score of at least
/// <see cref="SeeThreshold"/>), so at night only what's close by is noticed. With all-seeing on, everything on
/// the map is known at once. Water is kept one spot per <see cref="BucketM"/>-metre square.
/// </summary>
internal sealed class BotMemory
{
    /// <summary>How well a place must be seen to be remembered.</summary>
    public const int SeeThreshold = 10;

    /// <summary>At most this many sight lines are traced for unseen water in one survey (water out of sight at night is everywhere).</summary>
    public const int MostWaterTraces = 64;

    /// <summary>A survey every time the survivor has moved this many tiles...</summary>
    public const int SurveyStepTiles = 4;

    /// <summary>...or this long has passed (two game minutes).</summary>
    public const long SurveyEveryTicks = 2 * WorldClock.TicksPerGameMinute;

    /// <summary>Water is remembered one spot per square this big.</summary>
    public const int BucketM = 16;

    /// <summary>Water lies low: the height looked for on its tile, decimetres.</summary>
    public const int WaterHeightDm = 3;

    /// <summary>A source (a palm stand, a line of driftwood, a patch of greens): the height looked for, decimetres.</summary>
    public const int SourceHeightDm = 10;

    /// <summary>A fire pit's ring of stones.</summary>
    public const int PitHeightDm = 3;

    private readonly Dictionary<(long Bx, long By), (long X, long Y)> _water = new();
    private readonly HashSet<(long Bx, long By)> _waterGivenUp = new();
    private readonly SortedDictionary<int, KnownSource> _sources = new();
    private readonly SortedSet<(long X, long Y)> _pits = new();
    private (long Cx, long Cy, int Count, (long X, long Y)? Found)? _nearestWater;
    private long _lastSurveyTick = long.MinValue;
    private (long X, long Y) _lastSurveyAt;

    /// <summary>How many spots of fresh water it knows.</summary>
    public int WaterCount => _water.Count;

    /// <summary>How many resource sources it knows.</summary>
    public int SourceCount => _sources.Count;

    /// <summary>The fire pits it knows (its own included), in island order.</summary>
    public IReadOnlyCollection<(long X, long Y)> Pits => _pits;

    public IEnumerable<KnownSource> Sources => _sources.Values;

    /// <summary>Looks round if it's time (or <paramref name="force"/>): new water, sources and pits in sight are remembered.</summary>
    public void Survey(Simulation sim, Actor self, bool allSeeing, bool force = false)
    {
        var (ox, oy) = sim.IslandOrigin;
        TilePos p = self.Position;
        (long X, long Y) here = (ox + p.X, oy + p.Y);
        long now = sim.CurrentTick;
        bool moved = Math.Max(Math.Abs(here.X - _lastSurveyAt.X), Math.Abs(here.Y - _lastSurveyAt.Y)) >= SurveyStepTiles;
        if (!force && _lastSurveyTick != long.MinValue && !moved && now - _lastSurveyTick < SurveyEveryTicks)
            return;
        _lastSurveyTick = now;
        _lastSurveyAt = here;
        int range = sim.SensesOf(self).SightRangeTiles;
        WorldMap map = sim.Map;

        // water: every tile in range (a stream may be one tile wide), one spot per square
        int traces = 0;
        for (int dy = -range; dy <= range; dy++)
        {
            for (int dx = -range; dx <= range; dx++)
            {
                if (dx * dx + dy * dy > range * range)
                    continue;
                var t = new TilePos(p.X + dx, p.Y + dy);
                if (!map.InBounds(t) || sim.WaterSourceAt(t) != WaterSource.Fresh)
                    continue;
                long wx = ox + t.X, wy = oy + t.Y;
                var bucket = (Floor(wx, BucketM), Floor(wy, BucketM));
                if (_water.ContainsKey(bucket) || _waterGivenUp.Contains(bucket))
                    continue;
                if (!allSeeing)
                {
                    if (traces >= MostWaterTraces)
                        continue;
                    traces++;
                    if (PerceptionSystem.SightScore(sim, self, t, WaterHeightDm, false) < SeeThreshold)
                        continue;
                }
                _water[bucket] = (wx, wy);
            }
        }

        // sources: any on the map in range (all of them, all-seeing)
        if (sim.Sources is not null)
        {
            foreach (var (source, at) in sim.SourcesOnMap())
            {
                if (_sources.ContainsKey(source.Index))
                    continue;
                int sx = at.X - p.X, sy = at.Y - p.Y;
                if (!allSeeing && (sx * sx + sy * sy > range * range
                    || PerceptionSystem.SightScore(sim, self, at, SourceHeightDm, false) < SeeThreshold))
                    continue;
                _sources[source.Index] = new KnownSource(source.Index, source.Called, source.Kind.RequiredTool,
                    source.Kind.Yields.Select(y => y.Item).ToList(), ox + at.X, oy + at.Y);
            }
        }

        // fire pits
        foreach (FirePit pit in sim.Pits)
        {
            if (_pits.Contains((pit.X, pit.Y)) || sim.TileOf(pit) is not { } at)
                continue;
            int px = at.X - p.X, py = at.Y - p.Y;
            if (!allSeeing && (px * px + py * py > range * range
                || PerceptionSystem.SightScore(sim, self, at, PitHeightDm, false) < SeeThreshold))
                continue;
            _pits.Add((pit.X, pit.Y));
        }
    }

    /// <summary>A pit it dug or lit itself: it knows where that is.</summary>
    public void RememberPit(long x, long y) => _pits.Add((x, y));

    /// <summary>The nearest fresh water it knows to a place (island metres), within a distance; ties go to the northernmost, then westernmost.</summary>
    public (long X, long Y)? NearestWater(double x, double y, double withinM = double.PositiveInfinity)
    {
        // worked out again only when it has moved to another 8 m square or learnt of more water
        long cx = (long)Math.Floor(x / 8), cy = (long)Math.Floor(y / 8);
        (long X, long Y)? found;
        if (_nearestWater is { } kept && kept.Cx == cx && kept.Cy == cy && kept.Count == _water.Count)
            found = kept.Found;
        else
        {
            found = Nearest(x, y, double.PositiveInfinity);
            _nearestWater = (cx, cy, _water.Count, found);
        }
        return found is { } f && (f.X - x) * (f.X - x) + (f.Y - y) * (f.Y - y) <= withinM * withinM ? found : null;
    }

    private (long X, long Y)? Nearest(double x, double y, double withinM)
    {
        (long X, long Y)? best = null;
        double bestD = withinM * withinM;
        foreach (var spot in _water.Values)
        {
            double d = (spot.X - x) * (spot.X - x) + (spot.Y - y) * (spot.Y - y);
            if (d < bestD || d == bestD && best is { } b && (spot.Y, spot.X).CompareTo((b.Y, b.X)) < 0)
            {
                bestD = d;
                best = spot;
            }
        }
        return best;
    }

    /// <summary>It couldn't get to the water there (a cliff, a gorge, the sea in the way): forget that spot, and don't count it again.</summary>
    public void ForgetWater(long x, long y)
    {
        var bucket = (Floor(x, BucketM), Floor(y, BucketM));
        _water.Remove(bucket);
        _waterGivenUp.Add(bucket);
        _nearestWater = null;
    }

    /// <summary>
    /// The nearest known source that fits (island metres), not thought picked clean now, within a distance; ties go to the
    /// lower handle.
    /// </summary>
    public KnownSource? NearestSource(double x, double y, long now, Func<KnownSource, bool> fits, double withinM = double.PositiveInfinity)
    {
        KnownSource? best = null;
        double bestD = withinM * withinM;
        foreach (KnownSource s in _sources.Values)
        {
            if (s.EmptyUntil > now || !fits(s))
                continue;
            double d = (s.X - x) * (s.X - x) + (s.Y - y) * (s.Y - y);
            if (d < bestD)
            {
                bestD = d;
                best = s;
            }
        }
        return best;
    }

    /// <summary>The source with this handle, if it knows it.</summary>
    public KnownSource? Source(int index) => _sources.GetValueOrDefault(index);

    private static long Floor(long v, int size) => v >= 0 ? v / size : (v - size + 1) / size;
}
