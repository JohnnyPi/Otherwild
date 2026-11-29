using BlueHarvest.Sim.World.Generation;
using Xunit;
using Xunit.Abstractions;

namespace BlueHarvest.Sim.Tests;

/// <summary>
/// P4e: what the site program's seed checks read (<see cref="SiteProgramMeasures"/>): walks from the Court to every sector,
/// ruin and shipwreck beach, the ruins' facility areas, the pen, outstations, lines and ADM's footprint. Pinned from the
/// island lab (node tools/island-lab/checks.js --print, "pin" lines), which holds the same pins in checks.js.
/// </summary>
public class SiteProgramMeasuresTests
{
    private readonly ITestOutputHelper _output;

    public SiteProgramMeasuresTests(ITestOutputHelper output) => _output = output;

    public static IEnumerable<object[]> CaseNames => TestIslands.Cases.Keys.Select(k => new object[] { k });

    private static SiteProgramMeasures Measures(string name) => TestIslands.World(name).Measures().Program!;

    // node tools/island-lab/checks.js --print (29 Nov 2026)
    private static readonly Dictionary<string, string> Pinned = new()
    {
        ["Default"] = "missing= court=MEN:Ok:407.02052+VIT:Ok:110.129326+ORC:Ok:197.376085+WTH:Ok:202.570231+CHO:Ok:372.320109+DRW:Ok:271.074518 ruins=RUIN-01:same:Ok:543.520449+RUIN-02:same:Ok:143.66595+RUIN-03:same:Ok:190.023882+RUIN-04:same:Ok:265.772024+RUIN-05:same:Ok:360.550428+RUIN-06:none (offshore)/neighbour:Ok:264.281406+RUIN-07:- beaches=10:Ok+5:Ok+7:Ok+6:Ok+13:Ok+18:Ok+10:Ok+5:Ok+11:Ok+34+9:Ok+7:Ok+4:Ok+14:Ok+8:Ok+22:Ok+7:Ok+41:Ok+6:Ok+10:Ok+47+5:Ok+4+7:Ok+13:Ok+18:Ok+9:Ok+7:Ok+7:Ok+13:Ok+4:Ok+4:Ok+24+32+8+6+42:Ok+26+39:Ok+8:Ok pen=1 outstations=2/2/1 lines=4/4 adm=0/ placement=0",
        ["Seed12"] = "missing= court=MEN:Ok:424.637961+VIT:Ok:141.341637+ORC:Ok:54.722305+WTH:Ok:172.42738+CHO:Ok:325.317502+DRW:Ok:317.665312 ruins=RUIN-01:same:Ok:526.795741+RUIN-02:neighbour:Ok:115.786645+RUIN-03:neighbour:Ok:65.174643+RUIN-04:neighbour:Ok:190.83566+RUIN-05:same:Ok:317.115028+RUIN-06:none (offshore)/same:Ok:307.408701+RUIN-07:- beaches=14:Ok+18:Ok+8:Ok+4:Ok+6:Ok+4:Ok+4:Ok+4:Ok+7:Ok+4:Ok+6:Ok+6:Ok+15:Ok+12:Ok+7:Ok+16:Ok+5:Ok+5:Ok+29+7+4:Ok+8:Ok+12:Ok+10:Ok+7+13:Ok+5+10+19:Ok+15:Ok+27:Ok+5+18+4 pen=1 outstations=5/5/1 lines=4/4 adm=0/ placement=0",
        ["SmallNoCliffs"] = "missing= court=MEN:Ok:76.736416+VIT:Ok:122.787159+ORC:Ok:107.843507+WTH:Ok:97.101064+CHO:Ok:193.929836+DRW:Ok:98.321058 ruins=RUIN-01:neighbour:Ok:72.783594+RUIN-02:same:Ok:72.208869+RUIN-03:same:Ok:101.329553+RUIN-04:same:Ok:141.308628+RUIN-05:missing+RUIN-06:none (offshore)/same:Ok:108.170316+RUIN-07:- beaches=10:Ok+4:Ok+15:Ok+7:Ok+8+4+6:Ok+7:Ok+8+5:Ok+6:Ok+8 pen=1 outstations=5/5/2 lines=4/4 adm=0/ placement=0",
        ["CoolWet"] = "missing= court=MEN:Ok:296.026215+VIT:Ok:105.017889+ORC:Ok:85.334836+WTH:Ok:96.420797+CHO:Ok:218.141912+DRW:Ok:225.173776 ruins=RUIN-01:same:Ok:350.438816+RUIN-02:same:Ok:92.734041+RUIN-03:same:Ok:98.566+RUIN-04:same:Ok:177.025935+RUIN-05:same:Ok:236.286286+RUIN-06:none (offshore)/same:Ok:216.745717+RUIN-07:- beaches=10:Ok+17:Ok+44+7+4+4+7:Ok+9:Ok+8:Ok+6:Ok+4:Ok+4:Ok+29:Ok+4+17+5:Ok+12:Ok+6:Ok+8:Ok+4:Ok+5+7:Ok+4 pen=1 outstations=3/3/2 lines=4/4 adm=0/ placement=0",
    };

    [Theory]
    [MemberData(nameof(CaseNames))]
    public void Measures_MatchTheIslandLab(string name)
    {
        Assert.Equal(Pinned[name], Measures(name).Describe());
    }

    [Theory]
    [MemberData(nameof(CaseNames))]
    public void WithNothingShut_TheCourtsWalks_AreTheIslandsOwnWalkTable(string name)
    {
        IslandWorld world = TestIslands.World(name);
        SiteProgramMeasures m = Measures(name);
        Assert.True(m.CourtSite >= 0);
        var sites = m.CourtWalks.Select(w => w.Site).ToList();
        IReadOnlyList<PointRoute> routes = world.Works.ReachFrom(
            new[] { m.CourtSite }.Concat(sites).Select(s => (world.Works.Sites[s].X, world.Works.Sites[s].Y)).ToList());
        Assert.Equal(sites.Count, routes.Count);
        for (int k = 0; k < sites.Count; k++)
            Assert.Equal(world.Works.Walk[m.CourtSite][sites[k]], routes[k].MinutesAnyWay);
    }

    [Theory]
    [MemberData(nameof(CaseNames))]
    public void ShipwreckBeaches_AreLongEnough_AndOnlyClearOnesAreWalked(string name)
    {
        IslandWorld world = TestIslands.World(name);
        SiteProgramMeasures m = Measures(name);
        Assert.NotEmpty(m.Beaches);
        foreach (BeachStretch b in m.Beaches)
        {
            Assert.True(b.Cells >= SiteProgramMeasures.BeachMinCells);
            double nearest = world.Works.Sites.Min(t => GenMath.Hyp(t.X - b.X, t.Y - b.Y));
            Assert.Equal(nearest >= SiteProgramMeasures.BeachClearM, b.Clear);
            Assert.Equal(b.Clear, b.Status is not null);
            // walked from a beach cell of the main island
            int cell = (int)(b.Y / world.Shape.Cell) * world.Shape.Nx + (int)(b.X / world.Shape.Cell);
            Assert.Equal(CoastClass.Beach, world.Shape.Coast[cell]);
        }
        Assert.Equal(m.Beaches.Count(b => b.Status == RouteStatus.Ok), m.StartSites);
    }

    [Theory]
    [MemberData(nameof(CaseNames))]
    public void EveryRuin_IsListedOnce_WithItsAreaAndWalk(string name)
    {
        SiteProgramMeasures m = Measures(name);
        Assert.Equal(IslandWorks.AuthoredRuinTypes.Select(t => t.Id), m.Ruins.Select(r => r.Id));
        foreach (RuinCheck r in m.Ruins)
        {
            bool measured = r.Placed && r.Id != "RUIN-07";
            Assert.Equal(measured, r.Area is not null);
            Assert.Equal(measured, r.Walk is not null);
            Assert.Equal(measured && r.Role == "reef", r.LandingArea is not null);
        }
    }

    [Theory]
    [MemberData(nameof(CaseNames))]
    public void FacilityAreaNeighbours_AreMutual_AndReallyTouch(string name)
    {
        IslandWorld world = TestIslands.World(name);
        FacilityAreas areas = world.Areas();
        int nx = areas.Nx, n = areas.Nx * areas.Ny;
        var touching = new HashSet<(int, int)>();
        for (int i = 0; i < n; i++)
        {
            int a = areas.AreaOf(i);
            if (a < 0) continue;
            int right = i % nx + 1 < nx ? areas.AreaOf(i + 1) : -1, down = i + nx < n ? areas.AreaOf(i + nx) : -1;
            if (right >= 0 && right != a) { touching.Add((a, right)); touching.Add((right, a)); }
            if (down >= 0 && down != a) { touching.Add((a, down)); touching.Add((down, a)); }
        }
        int pairs = 0;
        for (int a = 0; a < areas.Count; a++)
        {
            Assert.DoesNotContain(a, areas.Neighbours(a));
            Assert.Equal(areas.Neighbours(a).OrderBy(x => x), areas.Neighbours(a));
            foreach (int b in areas.Neighbours(a))
            {
                Assert.True(touching.Contains((a, b)), $"{a} and {b} listed as neighbours but don't touch");
                Assert.True(areas.AreNeighbours(b, a));
                pairs++;
            }
        }
        Assert.Equal(touching.Count, pairs);
        Assert.False(areas.AreNeighbours(-1, 0));
    }

    /// <summary>Prints each golden island's measures, ready to paste into <see cref="Pinned"/>. Always passes.</summary>
    [Fact]
    public void Measures_Print()
    {
        foreach (string name in TestIslands.Cases.Keys)
        {
            _output.WriteLine($"[\"{name}\"] = \"{Measures(name).Describe()}\",");
            _output.WriteLine("// " + IslandReport.ProgramHeader());
            _output.WriteLine("// " + IslandReport.ProgramRow(Measures(name)));
        }
    }
}
