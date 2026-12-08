namespace Otherwild.Sim.World.Generation;

/// <summary>
/// Island generation settings. Defaults match the island lab (gen.js DEFAULTS, program 2); later stages add theirs.
/// Lengths are metres unless noted.
/// </summary>
public sealed record IslandParams
{
    public uint Seed { get; init; } = 7;
    /// <summary>Island size as a percentage of Oahu's frame (86 × 62 km). Crosswake Island is 100% (D-12); 75% was the base before P4c.</summary>
    public double Scale { get; init; } = 100;
    /// <summary>Coarse grid cell size.</summary>
    public double Cell { get; init; } = 128;
    /// <summary>Height of the younger shield's crest.</summary>
    public double Peak { get; init; } = 1100;
    /// <summary>Height of the saddle plain between the shields.</summary>
    public double Saddle { get; init; } = 240;
    /// <summary>Coastline roughness.</summary>
    public double Rough { get; init; } = 0.6;
    /// <summary>Domain warp in km (at full scale).</summary>
    public double Warp { get; init; } = 5;
    /// <summary>Trade wind direction, degrees the wind comes from (60 = from the ENE).</summary>
    public double Wind { get; init; } = 60;
    /// <summary>Rain multiplier.</summary>
    public double Rain { get; init; } = 1;
    /// <summary>Erosion strength.</summary>
    public double Erosion { get; init; } = 1;
    public int Iterations { get; init; } = 8;
    /// <summary>A depression this deep (m) and this large (km²) stays a lake.</summary>
    public double LakeDepth { get; init; } = 40;
    public double LakeArea { get; init; } = 0.15;
    /// <summary>Mean discharge (m³/s) at which a stream counts as a river.</summary>
    public double RiverQ { get; init; } = 0.1;
    /// <summary>Strength of the pali (windward wall), 0–1.</summary>
    public double Pali { get; init; } = 0.85;
    /// <summary>Sea-cliff retreat in km (at full scale).</summary>
    public double Cliffs { get; init; } = 1.2;

    // ---------- stage 3: climate ----------
    /// <summary>Sea-level air temperature, °C; it falls 6.5 °C per km of height.</summary>
    public double SeaTemp { get; init; } = 24;
    /// <summary>Height of the trade-wind cloud base, m.</summary>
    public double CloudBase { get; init; } = 650;
    /// <summary>Wetland multiplier.</summary>
    public double Wetlands { get; init; } = 1;

    // ---------- stage 4: the works ----------
    /// <summary>Paddock size multiplier (0 = no paddocks).</summary>
    public double PaddockSize { get; init; } = 1;
    /// <summary>0 turns the transit lines off.</summary>
    public double Transit { get; init; } = 1;
    /// <summary>How many lava tubes, shipwrecks and ruins to place.</summary>
    public int Tubes { get; init; } = 5;
    public int Wrecks { get; init; } = 10;
    public int Ruins { get; init; } = 16;

    /// <summary>The most coarse cells an island may have: about 50 times the full-size island's.</summary>
    public const long MaxCells = 16_000_000;

    /// <summary>The fewest coarse cells across (and down) an island may have.</summary>
    public const int MinCellsAcross = 32;

    /// <summary>
    /// Why these settings can't make an island, or null if they can: every number must be a real number, the size and
    /// cell size must give a grid of a sensible size, and amounts and counts can't be negative. Checked before any grid
    /// is allocated, so a damaged save or a bad command line fails with a clear message instead of running out of memory.
    /// </summary>
    public string? Problem()
    {
        foreach ((string name, double value) in new[]
        {
            (nameof(Scale), Scale), (nameof(Cell), Cell), (nameof(Peak), Peak), (nameof(Saddle), Saddle),
            (nameof(Rough), Rough), (nameof(Warp), Warp), (nameof(Wind), Wind), (nameof(Rain), Rain),
            (nameof(Erosion), Erosion), (nameof(LakeDepth), LakeDepth), (nameof(LakeArea), LakeArea),
            (nameof(RiverQ), RiverQ), (nameof(Pali), Pali), (nameof(Cliffs), Cliffs), (nameof(SeaTemp), SeaTemp),
            (nameof(CloudBase), CloudBase), (nameof(Wetlands), Wetlands), (nameof(PaddockSize), PaddockSize),
            (nameof(Transit), Transit),
        })
        {
            if (!double.IsFinite(value))
                return $"The island's {name} must be a number, not {value}.";
        }
        if (Scale <= 0)
            return $"The island's size must be more than 0%, not {Scale}%.";
        if (Cell <= 0)
            return $"The island's cell size must be more than 0 m, not {Cell} m.";
        double across = IslandAnchors.OahuW * Scale / 100 / Cell, down = IslandAnchors.OahuH * Scale / 100 / Cell;
        if (across < MinCellsAcross || down < MinCellsAcross)
            return $"A {Scale}% island in {Cell} m cells is only {across:0} by {down:0} cells; it needs at least {MinCellsAcross} each way.";
        if (across * down > MaxCells)
            return $"A {Scale}% island in {Cell} m cells would be {across:0} by {down:0} cells, more than {MaxCells:N0}.";
        if (Peak <= 0)
            return $"The island's peak must be above sea level, not {Peak} m.";
        if (Pali is < 0 or > 1)
            return $"The pali's strength runs from 0 to 1, not {Pali}.";
        foreach ((string name, double value) in new[]
        {
            (nameof(Saddle), Saddle), (nameof(Rough), Rough), (nameof(Warp), Warp), (nameof(Rain), Rain),
            (nameof(Erosion), Erosion), (nameof(LakeDepth), LakeDepth), (nameof(LakeArea), LakeArea),
            (nameof(RiverQ), RiverQ), (nameof(Cliffs), Cliffs), (nameof(CloudBase), CloudBase), (nameof(Wetlands), Wetlands),
            (nameof(PaddockSize), PaddockSize), (nameof(Transit), Transit), (nameof(Iterations), (double)Iterations),
            (nameof(Tubes), (double)Tubes), (nameof(Wrecks), (double)Wrecks), (nameof(Ruins), (double)Ruins),
        })
        {
            if (value < 0)
                return $"The island's {name} can't be negative ({value}).";
        }
        return null;
    }

    /// <summary>Throws, with <see cref="Problem"/>'s message, if these settings can't make an island.</summary>
    public void Check()
    {
        if (Problem() is { } problem)
            throw new ArgumentException(problem);
    }
}
