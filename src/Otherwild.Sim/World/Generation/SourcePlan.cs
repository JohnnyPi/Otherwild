using Otherwild.Content;
using Otherwild.Sim.Core;

namespace Otherwild.Sim.World.Generation;

/// <summary>
/// Where the island's resource sources are (P5a): placed by the island alone, so the same seed always gives the same
/// sources with the same <c>WorldInstanceId</c>s, whatever the run. The natural ones go by terrain on the 128 m grid:
/// palms on beaches, driftwood on the sand, vines where jungle meets open ground, greens at woodland margins, fish in
/// the reef shallows by the shore, and deadfall with dry tinder through open woodland and dry scrub (D2b). The salvage
/// goes in rooms: dead electronics in the Vitality Institute's lab and observation room, old cargo in the docks' cargo
/// halls, and one of each at the coastal service yard. The first of
/// each natural kind is the one nearest the coastal service yard, so the P5 slice's beach camp always has its set.
/// Counts scale with land. Nothing goes inside a compound, a paddock or a ruin.
/// <para>
/// This is the sim's plan, like <see cref="ItemPlan"/>: it reads the generator's grids and works but changes no tile,
/// so the golden hashes and the island lab don't see it. A source's 1 m spot is found later, on the ground its chunk
/// is generated with (<c>Simulation.SpotOf</c>).
/// </para>
/// </summary>
public static class SourcePlan
{
    /// <summary>
    /// One natural kind: its definition, its key, its terrain, how many per 100 km² of land, the least distance between
    /// two, and how far from the yard the camp's may be. The key seeds where they go and names their
    /// <c>WorldInstanceId</c>s. It's the catalog code the kind had before step 2.5 gave it a kebab-case ID, so the
    /// rename moved no source on any island and changed no instance ID in a save.
    /// </summary>
    private sealed record NaturalKind(string Local, string Key, SourceTerrain Terrain, double Per100Km2, double Spacing, double CampWithinM);

    private static readonly NaturalKind[] Natural =
    [
        new("coconut-palm-stand", "SRC-004", SourceTerrain.ShorelineGrove, 2.0, 700, 3000),
        new("beach-driftwood-line", "SRC-006", SourceTerrain.Beach, 1.5, 900, 3000),
        new("vine-thicket", "SRC-005", SourceTerrain.ForestEdge, 2.5, 700, 4000),
        new("edible-greens-patch", "SRC-009", SourceTerrain.ForestMargin, 2.0, 700, 4000),
        new("reef-fishing-ground", "SRC-011", SourceTerrain.ReefShallows, 1.0, 1000, 5000),
        new("dry-forest-understory", "SRC-007", SourceTerrain.DryWoodland, 3.5, 600, 3000), // D2b: the commonest, so a camp usually has deadfall near
    ];

    /// <summary>One salvage kind: its definition, its key (as a natural kind's), the rooms it's in, at which kinds of facility, and the room at the yard that gets one too.</summary>
    private sealed record IndoorKind(string Local, string Key, string[] Rooms, string[] Sites, string YardRoom);

    private static readonly IndoorKind[] Indoor =
    [
        new("disabled-lab-electronics", "SRC-023", ["Laboratory", "Observation room"], ["orgone"], "Electrical bench"),
        new("dock-cargo-residue", "SRC-036", ["Cargo hall", "Cargo room"], ["docks"], "Store"),
    ];

    /// <summary>The pack the plan's kinds come from (P11 moves the table into it).</summary>
    public const string Pack = "otherwild";

    /// <summary>Margins kept clear of works, in metres past their radius.</summary>
    private const double SiteMargin = 80, RuinMargin = 40;

    /// <summary>
    /// The island's sources, from the kinds the content has (a kind the packs don't define isn't placed). The same
    /// island always gives the same ledger, IDs, anchors and order.
    /// </summary>
    public static SourceLedger Build(IslandWorld world, ContentRegistry content)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(content);
        var ledger = new SourceLedger();
        IslandShape s = world.Shape;
        IslandWorks works = world.Works;
        ulong seed = (ulong)world.Params.Seed;
        double cell = s.Cell;
        int land = 0;
        for (int i = 0; i < s.N; i++)
            land += s.Land[i];
        double landKm2 = land * cell * cell / 1e6;
        Site? yard = works.Sites.FirstOrDefault(t => t.Kind == "yard");
        // the height as the chunks read it (32-bit), for finding the water's edge
        var height = new float[s.N];
        for (int i = 0; i < s.N; i++)
            height[i] = (float)s.Height[i];
        (double X, double Y) AnchorOf(NaturalKind natural, int cellAt) =>
            natural.Terrain is SourceTerrain.Beach or SourceTerrain.ReefShallows && Shore(s, height, cellAt) is { } edge
                ? edge
                : Anchor(seed, natural.Key, cellAt, s);

        foreach (NaturalKind kind in Natural)
        {
            if (Definition(content, kind.Local) is not { } definition)
                continue;
            var candidates = new List<int>();
            for (int i = 0; i < s.N; i++)
            {
                if (s.Land[i] != 0 && Fits(world, kind.Terrain, i) && Clear(works, s.CellX(i), s.CellY(i)))
                    candidates.Add(i);
            }
            int wanted = Math.Max(1, (int)Math.Round(landKm2 * kind.Per100Km2 / 100));
            var picked = new List<(double X, double Y)>();
            // the camp's first: the fitting cell nearest the coastal service yard, if one is near enough (and its
            // anchor, which for the shore kinds is out at the water's edge, is clear of the works too)
            if (yard is { } camp)
            {
                foreach (int i in candidates.OrderBy(c => Sq(s.CellX(c) - camp.X) + Sq(s.CellY(c) - camp.Y)).ThenBy(c => c))
                {
                    if (Sq(s.CellX(i) - camp.X) + Sq(s.CellY(i) - camp.Y) >= Sq(kind.CampWithinM))
                        break;
                    var (x, y) = AnchorOf(kind, i);
                    if (!Clear(works, x, y))
                        continue;
                    picked.Add((x, y));
                    break;
                }
            }
            // then the rest in the seed's order, kept apart
            foreach (int i in candidates.OrderBy(c => new StateHasher().Add(seed).Add("sources.place").Add(kind.Key).Add(c).Value).ThenBy(c => c))
            {
                if (picked.Count >= wanted)
                    break;
                var (x, y) = AnchorOf(kind, i);
                if (Clear(works, x, y) && picked.All(p => Sq(p.X - x) + Sq(p.Y - y) >= kind.Spacing * kind.Spacing))
                    picked.Add((x, y));
            }
            for (int slot = 0; slot < picked.Count; slot++)
                ledger.Add(IslandGen.InstanceId(world.Params.Seed, $"source.{kind.Key}:{slot}"), definition, kind.Terrain,
                    picked[slot].X, picked[slot].Y, fixedSpot: null);
        }

        foreach (IndoorKind kind in Indoor)
        {
            if (Definition(content, kind.Local) is not { } definition)
                continue;
            int slot = 0;
            foreach (var (room, free) in Rooms(works, kind))
            {
                // a free tile of the room, by the seed: the source's fixed spot
                var at = free[(int)(new StateHasher().Add(seed).Add("sources.place").Add(kind.Key).Add(room).Value % (ulong)free.Count)];
                ledger.Add(IslandGen.InstanceId(world.Params.Seed, $"source.{kind.Key}:{slot}"), definition, SourceTerrain.Indoor,
                    at.X + 0.5, at.Y + 0.5, fixedSpot: (at.X, at.Y));
                slot++;
            }
        }
        return ledger;
    }

    private static ResourceSourceDefinition? Definition(ContentRegistry content, string local) =>
        content.TryGet<ResourceSourceDefinition>(new ContentId($"{Pack}:{local}"), out var definition) ? definition : null;

    /// <summary>Whether a land cell is the kind's terrain, by the grids the generator keeps.</summary>
    private static bool Fits(IslandWorld world, SourceTerrain terrain, int i)
    {
        IslandShape s = world.Shape;
        byte[] biome = world.Climate.Biomes;
        switch (terrain)
        {
            case SourceTerrain.ShorelineGrove:
            case SourceTerrain.Beach:
                return s.Coast[i] == CoastClass.Beach;
            case SourceTerrain.ForestEdge:
                return (Biome)biome[i] is Biome.Moist or Biome.Wet
                    && AnyNeighbour(s, i, j => s.Land[j] != 0 && (Biome)biome[j] is Biome.Grassland or Biome.DryScrub or Biome.Strand
                        or Biome.Marsh or Biome.Mesic);
            case SourceTerrain.ForestMargin:
                return (Biome)biome[i] == Biome.Mesic
                    && AnyNeighbour(s, i, j => s.Land[j] != 0 && (Biome)biome[j] is Biome.Grassland or Biome.DryScrub);
            case SourceTerrain.ReefShallows:
                return s.Coast[i] != CoastClass.None && s.Coast[i] != CoastClass.Cliff && ReefNear(s, i);
            case SourceTerrain.DryWoodland:
                return (Biome)biome[i] is Biome.Mesic or Biome.DryScrub;
            default:
                return false;
        }
    }

    /// <summary>
    /// Whether reef or lagoon water lies within three cells (about 400 m) of a coast cell. The reef band starts 300 m
    /// out and the lagoon lies inside it, so a reef cell itself seldom touches the shore; the fish are in the shallows
    /// between.
    /// </summary>
    private static bool ReefNear(IslandShape s, int i)
    {
        int x = i % s.Nx, y = i / s.Nx;
        for (int dy = -3; dy <= 3; dy++)
            for (int dx = -3; dx <= 3; dx++)
            {
                int xx = x + dx, yy = y + dy;
                if (xx < 0 || yy < 0 || xx >= s.Nx || yy >= s.Ny)
                    continue;
                int j = yy * s.Nx + xx;
                if (s.Land[j] == 0 && s.Sea[j] is SeaBand.Reef or SeaBand.Lagoon)
                    return true;
            }
        return false;
    }

    /// <summary>Whether any of a cell's four neighbours on the grid passes the test.</summary>
    private static bool AnyNeighbour(IslandShape s, int i, Func<int, bool> test)
    {
        int x = i % s.Nx, y = i / s.Nx;
        return x > 0 && test(i - 1) || x < s.Nx - 1 && test(i + 1) || y > 0 && test(i - s.Nx) || y < s.Ny - 1 && test(i + s.Nx);
    }

    /// <summary>Whether a point is clear of every compound, paddock and ruin.</summary>
    private static bool Clear(IslandWorks works, double x, double y)
    {
        foreach (Site site in works.Sites)
            if (Sq(site.X - x) + Sq(site.Y - y) < Sq(site.R + SiteMargin))
                return false;
        foreach (Ruin ruin in works.Ruins)
            if (Sq(ruin.X - x) + Sq(ruin.Y - y) < Sq(ruin.R + RuinMargin))
                return false;
        foreach (AuthoredRuin ruin in works.AuthoredRuins)
            if (ruin.Placed && Sq(ruin.X - x) + Sq(ruin.Y - y) < Sq(ruin.R + RuinMargin))
                return false;
        foreach (Paddock paddock in works.Paddocks)
            if (Inside(paddock.Poly, x, y))
                return false;
        return true;
    }

    /// <summary>Whether a point is inside a closed polygon (x0, y0, x1, y1, …), by the even-odd rule.</summary>
    private static bool Inside(double[] poly, double x, double y)
    {
        bool inside = false;
        int n = poly.Length / 2;
        for (int a = 0, b = n - 1; a < n; b = a++)
        {
            double ax = poly[2 * a], ay = poly[2 * a + 1], bx = poly[2 * b], by = poly[2 * b + 1];
            if (ay > y != by > y && x < (bx - ax) * (y - ay) / (by - ay) + ax)
                inside = !inside;
        }
        return inside;
    }

    /// <summary>
    /// For driftwood and fish: the water's edge out from a coast cell, where the height the chunks start from first
    /// drops below the sea, walking 2 m at a time toward its first neighbour at sea (the four sides, then the corners).
    /// The cell's centre is often 60 m inland, so a spot looked for in its chunk would miss the shore; this one is on
    /// it. Null if no neighbour is at sea or the height never drops below it on the way.
    /// </summary>
    private static (double X, double Y)? Shore(IslandShape s, float[] height, int i)
    {
        int x = i % s.Nx, y = i / s.Nx;
        double cx = s.CellX(i), cy = s.CellY(i), cell = s.Cell;
        foreach (var (dx, dy) in Toward)
        {
            int xx = x + dx, yy = y + dy;
            if (xx < 0 || yy < 0 || xx >= s.Nx || yy >= s.Ny || s.Land[yy * s.Nx + xx] != 0)
                continue;
            double length = Math.Sqrt(dx * dx + dy * dy) * cell;
            for (double step = 0; step <= length; step += 2)
            {
                double px = cx + dx * cell * step / length, py = cy + dy * cell * step / length;
                if (IslandChunker.Bicubic(height, s.Nx, s.Ny, px / cell - 0.5, py / cell - 0.5) < 0)
                    return (px, py);
            }
        }
        return null;
    }

    private static readonly (int Dx, int Dy)[] Toward = [(1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (-1, 1), (1, -1), (-1, -1)];

    /// <summary>A source's anchor in its cell: the centre, moved by the seed up to 40 m each way.</summary>
    private static (double X, double Y) Anchor(ulong seed, string local, int i, IslandShape s)
    {
        ulong h = new StateHasher().Add(seed).Add("sources.anchor").Add(local).Add(i).Value;
        double dx = (int)(h % 81) - 40, dy = (int)(h / 81 % 81) - 40;
        return (s.CellX(i) + dx, s.CellY(i) + dy);
    }

    /// <summary>The rooms a salvage kind goes in, in the works' order, each with its free floor: the kind's rooms at its facilities, then the yard's room.</summary>
    private static IEnumerable<(string Label, List<(int X, int Y)> Free)> Rooms(IslandWorks works, IndoorKind kind)
    {
        var siteKinds = new Dictionary<string, string>();
        foreach (Site site in works.Sites)
            siteKinds.TryAdd(site.Name, site.Kind);
        var furniture = new Dictionary<int, List<Prim>>();
        foreach (Prim p in works.Prims.InOrder())
        {
            if (p.Kind != PrimKind.Furniture)
                continue;
            if (!furniture.TryGetValue(p.Label, out var list))
                furniture[p.Label] = list = new List<Prim>();
            list.Add(p);
        }
        foreach (Prim building in works.Prims.InOrder())
        {
            if (building.Kind != PrimKind.Building || building.Rooms is not { Count: > 0 } rooms)
                continue;
            var doors = building.Doors ?? new List<(int X, int Y)>();
            foreach (Room room in rooms)
            {
                string label = works.Labels[room.Label];
                string[] parts = label.Split(" · ");
                string siteKind = siteKinds.GetValueOrDefault(parts[0], "");
                string name = parts[^1];
                bool wanted = kind.Sites.Contains(siteKind) && kind.Rooms.Contains(name) || siteKind == "yard" && name == kind.YardRoom;
                if (!wanted)
                    continue;
                var free = ItemPlan.FreeTiles(room, furniture.GetValueOrDefault(room.Label), doors);
                if (free.Count > 0)
                    yield return (label, free);
            }
        }
    }

    private static double Sq(double v) => v * v;
}
