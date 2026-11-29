using System.Globalization;

namespace BlueHarvest.Sim.World.Generation;

/// <summary>The walk from the Court to one sector's compound.</summary>
public sealed record SectorWalk(string Sector, int Site, PointRoute Route);

/// <summary>
/// One authored ruin as the checks see it. Area: which facility area its perimeter lies in, against its sector compound's
/// ("same", "neighbour", "other", or "none (offshore)"); LandingArea: the same for RUIN-06's landing on the shore. Both are
/// null for a ruin not placed and for RUIN-07 (the Court itself), and so is Walk, the walk from the Court.
/// </summary>
public sealed record RuinCheck(string Id, string Role, bool Placed, string? Reason, string? Area, string? LandingArea, PointRoute? Walk);

/// <summary>
/// A stretch of beach coast on the main island, long enough for a shipwreck start: walked to from its cell nearest the
/// stretch's mean. Clear: at least <see cref="SiteProgramMeasures.BeachClearM"/> from every site; only clear stretches are
/// walked, so Status is null for the others.
/// </summary>
public sealed record BeachStretch(double X, double Y, int Cells, bool Clear, RouteStatus? Status);

/// <summary>
/// What the site program's seed checks read (P4e; the island lab's checks.js programMeasures): walks from the Court to every
/// sector, every authored ruin's perimeter and every shipwreck beach, all in one <see cref="IslandWorks.ReachFrom"/>; which
/// facility area each ruin lies in; the raptor pen, the outstations, the ley lines, Central Administration's footprint and
/// the program's placement failures. Only reads the island.
/// </summary>
public sealed record SiteProgramMeasures
{
    /// <summary>A shipwreck beach is a stretch of beach coast of at least this many island-map cells (512 m at 128 m)…</summary>
    public const int BeachMinCells = 4;

    /// <summary>…at least this far from every site, m, and walkable from the Court.</summary>
    public const double BeachClearM = 2000;

    /// <summary>The Court's site index, or −1 when there is no Court (then nothing is walked).</summary>
    public required int CourtSite { get; init; }

    /// <summary>Sector codes with no compound, then "Court" when the Court is missing.</summary>
    public required IReadOnlyList<string> Missing { get; init; }

    /// <summary>The Court to each sector compound that was placed, in <see cref="IslandWorks.SectorCodes"/> order.</summary>
    public required IReadOnlyList<SectorWalk> CourtWalks { get; init; }

    /// <summary>The seven authored ruins, in the program's order.</summary>
    public required IReadOnlyList<RuinCheck> Ruins { get; init; }

    public required IReadOnlyList<BeachStretch> Beaches { get; init; }
    public required bool RaptorPen { get; init; }
    public required int Outstations { get; init; }
    public required int OutstationsWanted { get; init; }
    public required int OutstationsMaxPerSector { get; init; }
    public required int LeyLines { get; init; }
    public required int SurveyPosts { get; init; }

    /// <summary>Whether Central Administration's footprint was reserved; its half-cells over sea or lake; the kinds of sites over it.</summary>
    public required bool HasAdm { get; init; }
    public required int AdmWetCells { get; init; }
    public required IReadOnlyList<string> AdmUnder { get; init; }

    /// <summary>The site program's placement failures other than ruins' ("key: reason"); the ruin check covers those.</summary>
    public required IReadOnlyList<string> Placement { get; init; }

    /// <summary>Shipwreck beaches walkable from the Court.</summary>
    public int StartSites => Beaches.Count(b => b.Status == RouteStatus.Ok);

    /// <summary>The slowest walkable Court–sector walk, minutes (0 when none is walkable).</summary>
    public double SlowestCourtMinutes => CourtWalks.Where(w => w.Route.Status == RouteStatus.Ok).Select(w => w.Route.Minutes).DefaultIfEmpty(0).Max();

    /// <summary>Ruins whose perimeter (RUIN-06: its landing) is outside its sector's facility area and that area's neighbours.</summary>
    public IReadOnlyList<string> RuinsOutOfArea =>
        Ruins.Where(r => r.Area is not null && (r.Role == "reef" ? r.LandingArea : r.Area) == "other").Select(r => r.Id).ToList();

    /// <summary>Ruins not placed ("RUIN-05 (reason)") or not walkable from the Court ("RUIN-02 NeedsTunnel").</summary>
    public IReadOnlyList<string> RuinsNotWalkable =>
        Ruins.Where(r => !r.Placed || (r.Walk is not null && r.Walk.Status != RouteStatus.Ok))
            .Select(r => r.Placed ? $"{r.Id} {r.Walk!.Status}" : $"{r.Id} ({r.Reason})").ToList();

    /// <summary>
    /// Every walk and ruin in one line, the form SiteProgramMeasuresTests pins and the island lab prints (checks.js --print).
    /// </summary>
    public string Describe()
    {
        static string Walk(PointRoute r) => $"{r.Status}:{(double.IsFinite(r.Minutes) ? F6(r.Minutes) : "inf")}";
        string court = string.Join("+", CourtWalks.Select(w => $"{w.Sector}:{Walk(w.Route)}{(w.Route.MustFord ? ":ford" : "")}"));
        string ruins = string.Join("+", Ruins.Select(r => r.Placed
            ? $"{r.Id}:{r.Area ?? "-"}{(r.LandingArea is null ? "" : "/" + r.LandingArea)}{(r.Walk is null ? "" : ":" + Walk(r.Walk))}"
            : $"{r.Id}:missing"));
        string beaches = string.Join("+", Beaches.Select(b => b.Cells.ToString(CultureInfo.InvariantCulture) + (b.Clear ? ":" + (b.Status?.ToString() ?? "-") : "")));
        string I(int v) => v.ToString(CultureInfo.InvariantCulture);
        return string.Join(" ",
            "missing=" + string.Join("+", Missing),
            "court=" + court,
            "ruins=" + ruins,
            "beaches=" + beaches,
            $"pen={(RaptorPen ? 1 : 0)}",
            $"outstations={I(Outstations)}/{I(OutstationsWanted)}/{I(OutstationsMaxPerSector)}",
            $"lines={I(LeyLines)}/{I(SurveyPosts)}",
            "adm=" + (HasAdm ? $"{I(AdmWetCells)}/{string.Join("+", AdmUnder)}" : "none"),
            $"placement={I(Placement.Count)}");
    }

    internal static string F6(double v) => v.ToString("0.######", CultureInfo.InvariantCulture);

    /// <summary>Measures a generated island's site program. Reads only.</summary>
    public static SiteProgramMeasures Measure(IslandWorld world)
    {
        IslandShape s = world.Shape;
        IslandWorks w = world.Works;
        SiteProgram p = w.Program;
        IReadOnlyList<Site> sites = w.Sites;
        int nx = s.Nx, ny = s.Ny, n = s.N;
        double cell = s.Cell;

        int court = -1;
        for (int a = 0; a < sites.Count && court < 0; a++) if (sites[a].Kind == "court") court = a;
        int SectorSiteOf(string sector)
        {
            string siteKind = IslandWorks.SectorSite[sector];
            for (int a = 0; a < sites.Count; a++) if (sites[a].Kind == siteKind) return a;
            return -1;
        }
        var missing = IslandWorks.SectorCodes.Where(sector => SectorSiteOf(sector) < 0).ToList();
        if (court < 0) missing.Add("Court");

        // beaches: stretches of beach coast on the main island, each walked to from its cell nearest the stretch's mean
        var label = new int[n];
        List<int> pieces = GenGrid.Components(s.Land, nx, ny, label);
        int main = -1;
        for (int k = 0; k < pieces.Count; k++) if (main < 0 || pieces[k] > pieces[main]) main = k;
        var beachMask = new byte[n];
        for (int i = 0; i < n; i++) if (main >= 0 && s.Coast[i] == CoastClass.Beach && label[i] == main) beachMask[i] = 1;
        var beachLabel = new int[n];
        List<int> beachSizes = GenGrid.Components(beachMask, nx, ny, beachLabel);
        var cellsOf = new List<int>[beachSizes.Count];
        for (int k = 0; k < cellsOf.Length; k++) cellsOf[k] = new List<int>();
        for (int i = 0; i < n; i++) if (beachLabel[i] >= 0) cellsOf[beachLabel[i]].Add(i);
        var stretches = new List<(double X, double Y, int Cells, bool Clear)>();
        for (int k = 0; k < beachSizes.Count; k++)
        {
            if (beachSizes[k] < BeachMinCells) continue;
            List<int> cells = cellsOf[k];
            double sx = 0, sy = 0;
            foreach (int i in cells) { sx += (i % nx + 0.5) * cell; sy += (i / nx + 0.5) * cell; }
            double mx = sx / cells.Count, my = sy / cells.Count, bd = 1e30;
            int bi = cells[0];
            foreach (int i in cells)
            {
                double d = GenMath.Hyp((i % nx + 0.5) * cell - mx, (i / nx + 0.5) * cell - my);
                if (d < bd) { bd = d; bi = i; }
            }
            double x = (bi % nx + 0.5) * cell, y = (bi / nx + 0.5) * cell;
            bool clear = sites.All(t => GenMath.Hyp(t.X - x, t.Y - y) >= BeachClearM);
            stretches.Add((x, y, beachSizes[k], clear));
        }

        // the walks: the Court first, then the sectors, the ruins and the clear beaches, in that order
        var courtWalks = new List<SectorWalk>();
        var ruinWalks = new Dictionary<string, PointRoute>(StringComparer.Ordinal);
        var beachStatus = new RouteStatus?[stretches.Count];
        if (court >= 0)
        {
            var points = new List<(double X, double Y)> { (sites[court].X, sites[court].Y) };
            var what = new List<(int Kind, string Key, int Index)>();
            foreach (string code in IslandWorks.SectorCodes)
            {
                int site = SectorSiteOf(code);
                if (site < 0) continue;
                points.Add((sites[site].X, sites[site].Y));
                what.Add((0, code, site));
            }
            foreach (AuthoredRuin r in p.Ruins)
            {
                if (!r.Placed || r.Id == "RUIN-07") continue;
                points.Add(r.Landing ?? (r.X, r.Y));
                what.Add((1, r.Id, -1));
            }
            for (int k = 0; k < stretches.Count; k++)
            {
                if (!stretches[k].Clear) continue;
                points.Add((stretches[k].X, stretches[k].Y));
                what.Add((2, "", k));
            }
            IReadOnlyList<PointRoute> routes = w.ReachFrom(points);
            for (int k = 0; k < routes.Count; k++)
            {
                (int kind, string key, int index) = what[k];
                if (kind == 0) courtWalks.Add(new SectorWalk(key, index, routes[k]));
                else if (kind == 1) ruinWalks[key] = routes[k];
                else beachStatus[index] = routes[k].Status;
            }
        }

        // which facility area each ruin lies in, against its sector compound's
        FacilityAreas areas = world.Areas();
        string AreaWord(int a, int home, bool offshoreWord) =>
            a == home ? "same" : a >= 0 && areas.AreNeighbours(home, a) ? "neighbour" : a < 0 && offshoreWord ? "none (offshore)" : "other";
        var ruins = new List<RuinCheck>();
        foreach (AuthoredRuin r in p.Ruins)
        {
            string? area = null, landingArea = null;
            PointRoute? walk = null;
            if (r.Placed && r.Id != "RUIN-07")
            {
                area = AreaWord(areas.AreaOf(r.Cell), r.SectorSite, offshoreWord: true);
                if (r.Type.Role == "reef")
                {
                    (double lx, double ly) = r.Landing ?? (r.X, r.Y);
                    int lc = Math.Min(ny - 1, (int)Math.Floor(ly / cell)) * nx + Math.Min(nx - 1, (int)Math.Floor(lx / cell));
                    landingArea = AreaWord(areas.AreaOf(lc), r.SectorSite, offshoreWord: false);
                }
                walk = ruinWalks.GetValueOrDefault(r.Id);
            }
            ruins.Add(new RuinCheck(r.Id, r.Type.Role, r.Placed, r.Reason, area, landingArea, walk));
        }

        var perSector = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (Outstation o in p.Outstations) perSector[o.Sector] = perSector.GetValueOrDefault(o.Sector) + 1;

        return new SiteProgramMeasures
        {
            CourtSite = court,
            Missing = missing,
            CourtWalks = courtWalks,
            Ruins = ruins,
            Beaches = stretches.Select((b, k) => new BeachStretch(b.X, b.Y, b.Cells, b.Clear, beachStatus[k])).ToList(),
            RaptorPen = sites.Any(t => t.Kind == "raptors"),
            Outstations = p.Outstations.Count,
            OutstationsWanted = p.OutstationCount,
            OutstationsMaxPerSector = perSector.Count == 0 ? 0 : perSector.Values.Max(),
            LeyLines = p.Lines.Count,
            SurveyPosts = p.Lines.Count(l => l.Survey >= 0),
            HasAdm = p.Adm is not null,
            AdmWetCells = p.Adm?.WetCells ?? 0,
            AdmUnder = p.Adm is null ? [] : p.Adm.Under.ToList(),
            Placement = p.Failures.Where(f => !f.Key.StartsWith("ruin:", StringComparison.Ordinal)).Select(f => $"{f.Key}: {f.Reason}").ToList(),
        };
    }
}
