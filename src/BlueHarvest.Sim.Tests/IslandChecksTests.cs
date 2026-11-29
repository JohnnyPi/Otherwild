using BlueHarvest.Sim.World.Generation;
using Xunit;
using Xunit.Abstractions;

namespace BlueHarvest.Sim.Tests;

/// <summary>
/// Step 24c: seed checks as data (<see cref="IslandChecks"/>). Each check is tried just past and just short of
/// its threshold on the Default island's measures, edited with record "with" copies, so no island is generated
/// for them. The golden islands' full validation (routes included) is pinned from the step 24c run.
/// </summary>
public class IslandChecksTests
{
    private readonly ITestOutputHelper _output;

    public IslandChecksTests(ITestOutputHelper output) => _output = output;

    public static IEnumerable<object[]> CaseNames => TestIslands.Cases.Keys.Select(k => new object[] { k });

    private static IslandCheckContext Measures(string name) => TestIslands.World(name).Measures();

    private static IslandStats Default => Measures("Default").Stats;

    /// <summary>Default's routes with every pair walkable, so the route check stays out of the stats checks' way.</summary>
    private static IslandReach AllWalkable(string name)
    {
        IslandReach reach = Measures(name).Reach;
        return reach with { Routes = reach.Routes.Select(r => r with { Status = RouteStatus.Ok }).ToList() };
    }

    private static IslandValidation Run(IslandStats stats, IslandReach? reach = null) =>
        IslandChecks.Run(new IslandCheckContext(stats, reach ?? AllWalkable("Default")));

    private static string[] Keys(IslandValidation v) => v.Failures.Concat(v.Warnings).Select(r => r.Key).ToArray();

    [Fact]
    public void TheTable_HasUniqueKeysAndBothSeverities()
    {
        var keys = IslandChecks.All.Select(c => c.Key).ToList();
        Assert.Equal(keys.Count, keys.Distinct().Count());
        Assert.Contains(IslandChecks.All, c => c.Severity == CheckSeverity.Fail);
        Assert.Contains(IslandChecks.All, c => c.Severity == CheckSeverity.Warn);
        Assert.Equal(IslandChecks.BeachMinShare, IslandReport.DecidedBeachShare);
    }

    [Theory]
    [InlineData("Default", new string[0])]
    [InlineData("Seed12", new[] { "islets" })]
    [InlineData("SmallNoCliffs", new string[0])]
    [InlineData("CoolWet", new[] { "islets" })]
    public void GoldenIslands_PassTheStatsChecks(string name, string[] expected)
    {
        // from the pinned measures: Seed12 has 2 islets and CoolWet 9; everything else is well inside the thresholds
        IslandValidation v = IslandChecks.Run(new IslandCheckContext(Measures(name).Stats, AllWalkable(name)));
        Assert.Equal(expected, Keys(v));
        Assert.True(v.Passed);
    }

    [Theory]
    [InlineData(0.215, false)]
    [InlineData(0.225, true)]
    [InlineData(0.415, true)]
    [InlineData(0.425, false)]
    public void Land_MustBeInItsBand(double share, bool passes)
    {
        IslandStats s = Default with { LandCells = (int)(Default.Cells * share) };
        Assert.Equal(passes, !Keys(Run(s)).Contains("land"));
    }

    [Theory]
    [InlineData(0.295, false)]
    [InlineData(0.305, true)]
    public void Lowland_NeedsThirtyPercent(double share, bool passes)
    {
        IslandStats s = Default with { LowlandCells = (int)(Default.DryCells * share) };
        IslandValidation v = Run(s);
        Assert.Equal(passes, !Keys(v).Contains("lowland"));
        if (!passes) Assert.Contains(v.Failures, f => f.Key == "lowland" && f.Reason.Contains("need 30%"));
    }

    [Theory]
    [InlineData(0.145, false)]
    [InlineData(0.155, true)]
    public void Beach_NeedsFifteenPercent(double share, bool passes)
    {
        IslandStats s = Default with { MainBeachCells = (int)(Default.MainCoastCells * share) };
        Assert.Equal(passes, !Keys(Run(s)).Contains("beach"));
    }

    [Theory]
    [InlineData(0.925, false)]
    [InlineData(0.935, true)]
    public void WalkableGround_NeedsNinetyThreePercent(double share, bool passes)
    {
        IslandStats s = Default with { WalkableConnectedCells = (int)(Default.DryCells * share) };
        Assert.Equal(passes, !Keys(Run(s)).Contains("walkable"));
    }

    [Fact]
    public void AMajorFacilityShort_Fails()
    {
        IslandStats s = Default with { Facilities = Default.Facilities.Select(f => f.Key == "docks" ? f with { Placed = 1 } : f).ToList() };
        IslandValidation v = Run(s);
        Assert.Contains(v.Failures, f => f.Key == "facilities" && f.Reason.Contains("1 of 2"));
        Assert.False(v.Passed);
    }

    [Fact]
    public void AMinorFacilityShort_OnlyWarns_UnlessNoneArePlaced()
    {
        IslandStats one = Default with { Facilities = Default.Facilities.Select(f => f.Key == "watch" ? f with { Placed = 2 } : f).ToList() };
        IslandValidation v = Run(one);
        Assert.Equal(new[] { "facilities-minor" }, Keys(v));
        Assert.True(v.Passed);

        IslandStats none = Default with { Facilities = Default.Facilities.Select(f => f.Key == "watch" ? f with { Placed = 0 } : f).ToList() };
        Assert.Contains(Run(none).Failures, f => f.Key == "facilities");
    }

    [Fact]
    public void AMissingPaddock_Fails()
    {
        IslandValidation v = Run(Default with { PaddocksPlaced = Default.PaddocksWanted - 1 });
        Assert.Equal(new[] { "paddocks" }, v.Failures.Select(f => f.Key).ToArray());
    }

    [Fact]
    public void RiversThatMissTheSea_OrInlandPits_OnlyWarn()
    {
        IslandValidation short1 = Run(Default with { RiversToSea = Default.Rivers - 1 });
        Assert.Equal(new[] { "rivers" }, Keys(short1));
        Assert.True(short1.Passed);

        IslandValidation pit = Run(Default with { PitCells = 1, CoastalPitCells = 0 });
        Assert.Equal(new[] { "rivers" }, Keys(pit));
        Assert.True(pit.Passed);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(2, false)]
    [InlineData(3, true)]
    [InlineData(8, true)]
    [InlineData(9, false)]
    public void Islets_ThreeToEight_OrAWarning(int islets, bool passes)
    {
        IslandStats s = Default with { OtherLandKm2 = Enumerable.Repeat(1.0, islets).ToList() };
        IslandValidation v = Run(s);
        Assert.Equal(passes, !Keys(v).Contains("islets"));
        Assert.True(v.Passed);
    }

    [Fact]
    public void AKeySitePairThatCantBeWalked_Fails()
    {
        IslandReach walkable = AllWalkable("Default");
        IslandReach gap = walkable with
        {
            Routes = walkable.Routes.Select((r, i) => i == 0 ? r with { Status = RouteStatus.NeedsTunnel } : r).ToList(),
        };
        IslandValidation v = Run(Default, gap);
        Assert.Contains(v.Failures, f => f.Key == "anchors" && f.Reason.Contains("1 need a tunnel"));
        Assert.True(Run(Default, walkable).Passed);
    }

    [Fact]
    public void ABrokenIsland_FailsWithNamedReasons()
    {
        // its own island, never a shared one: the land mask is cleared after generation
        IslandWorld world = IslandWorld.Generate(new IslandParams { Seed = 3, Scale = 50 });
        Array.Clear(world.Shape.Land);
        IslandValidation v = world.Validate();
        string[] failed = v.Failures.Select(f => f.Key).ToArray();
        Assert.Contains("land", failed);
        Assert.Contains("lowland", failed);
        Assert.Contains("beach", failed);
        Assert.Contains("walkable", failed);
        Assert.False(v.Passed);
        Assert.Contains("land 0% of the frame", v.FailureSummary);
    }

    [Fact]
    public void Validate_RunsOnceAndAgreesWithTheTable()
    {
        IslandWorld world = TestIslands.World("Seed12");
        IslandValidation first = world.Validate();
        Assert.Same(first, world.Validate());
        Assert.Same(world.Measures(), world.Measures());
        Assert.Equal(Keys(IslandChecks.Run(world.Measures())), Keys(first));
    }

    [Fact]
    public void Report_HasTheChecksSection()
    {
        IslandWorld world = TestIslands.World("Seed12");
        IslandCheckContext m = world.Measures();
        IslandSeedResult[] results =
        [
            new IslandSeedResult(12, m.Stats, 1.0, Reach: m.Reach, Validation: world.Validate()),
            new IslandSeedResult(13, null, 0.2, "boom"),
        ];
        string md = IslandReport.Markdown(results, new IslandReportSettings(12, 2, 75, 1));
        Assert.Contains("## Checks", md);
        Assert.Contains("| Islets (`islets`) | Warn | 1 | 12 |", md);

        string[] lines = IslandReport.Csv(results).Replace("\r", "").Split('\n', StringSplitOptions.RemoveEmptyEntries);
        int fields = lines[0].Split(',').Length;
        Assert.All(lines, line => Assert.Equal(fields, line.Split(',').Length));
        Assert.Contains("passed,failed_checks,warned_checks", lines[0]);
        Assert.Contains("Checks: ", IslandReport.ConsoleSummary(results));
    }

    // ---------- the site program's checks (P4e), on Default's program measures edited with "with" copies ----------

    private static SiteProgramMeasures DefaultProgram => Measures("Default").Program!;

    private static IslandValidation RunProgram(SiteProgramMeasures program, IslandStats? stats = null) =>
        IslandChecks.Run(new IslandCheckContext(stats ?? Default, AllWalkable("Default"), program));

    private static PointRoute Walk(RouteStatus status, double minutes = 60) =>
        new(status, status == RouteStatus.Ok ? minutes : double.PositiveInfinity, minutes, false);

    [Fact]
    public void TheProgramChecks_PassOnDefault_AndStayQuietWithoutTheirMeasures()
    {
        Assert.Empty(Keys(RunProgram(DefaultProgram)));
        var program = DefaultProgram with { Missing = ["CHO"], LeyLines = 0, HasAdm = false };
        Assert.Contains("sectors", Keys(RunProgram(program)));
        Assert.Empty(Keys(IslandChecks.Run(new IslandCheckContext(Default, AllWalkable("Default")))));
    }

    [Fact]
    public void AMissingSectorOrCourt_Fails()
    {
        IslandValidation v = RunProgram(DefaultProgram with { Missing = ["CHO", "Court"] });
        Assert.Contains(v.Failures, f => f.Key == "sectors" && f.Reason == "missing: CHO, Court");
    }

    [Fact]
    public void ACourtToSectorWalk_ThatCantBeWalked_Fails()
    {
        var walks = DefaultProgram.CourtWalks.Select((w, i) => i == 2 ? w with { Route = Walk(RouteStatus.NeedsTunnel) } : w).ToList();
        IslandValidation v = RunProgram(DefaultProgram with { CourtWalks = walks });
        Assert.Contains(v.Failures, f => f.Key == "court-routes" && f.Reason == "Court to ORC NeedsTunnel");
    }

    [Theory]
    [InlineData(19.9, false)]
    [InlineData(20.0, false)]
    [InlineData(20.1, true)]
    public void TheSlowestCourtWalk_OverTwentyHours_OnlyWarns(double hours, bool warns)
    {
        var walks = DefaultProgram.CourtWalks.Select((w, i) => i == 0 ? w with { Route = Walk(RouteStatus.Ok, hours * 60) } : w).ToList();
        IslandValidation v = RunProgram(DefaultProgram with { CourtWalks = walks });
        Assert.Equal(warns, v.Warnings.Any(f => f.Key == "travel"));
        Assert.True(v.Passed);
    }

    [Theory]
    [InlineData(2, false)]
    [InlineData(3, true)]
    public void ShipwreckStarts_NeedThreeWalkableBeaches(int walkable, bool passes)
    {
        var beaches = Enumerable.Range(0, 6).Select(k => new BeachStretch(0, 0, 5, true, k < walkable ? RouteStatus.Ok : RouteStatus.NoRoute))
            .Append(new BeachStretch(0, 0, 9, false, null)).ToList();
        IslandValidation v = RunProgram(DefaultProgram with { Beaches = beaches });
        Assert.Equal(passes, !Keys(v).Contains("start-sites"));
        if (!passes) Assert.Contains(v.Failures, f => f.Key == "start-sites" && f.Reason == "2 shipwreck beaches, need 3");
    }

    [Fact]
    public void ARuinNotPlaced_OrNotWalkableFromTheCourt_Fails()
    {
        var ruins = DefaultProgram.Ruins.Select(r => r.Id switch
        {
            "RUIN-02" => r with { Walk = Walk(RouteStatus.NeedsDeepWater) },
            "RUIN-05" => r with { Placed = false, Reason = "no cliff ground", Area = null, Walk = null },
            _ => r,
        }).ToList();
        IslandValidation v = RunProgram(DefaultProgram with { Ruins = ruins });
        Assert.Contains(v.Failures, f => f.Key == "ruins" && f.Reason == "RUIN-02 NeedsDeepWater; RUIN-05 (no cliff ground)");
    }

    [Fact]
    public void ARuinOutsideItsSectorsAreaAndItsNeighbours_Fails_RuinSixByItsLanding()
    {
        RuinCheck Edit(RuinCheck r, string? area, string? landing = null) => r with { Area = area, LandingArea = landing ?? r.LandingArea };
        var far = DefaultProgram.Ruins.Select(r => r.Id == "RUIN-03" ? Edit(r, "other") : r).ToList();
        Assert.Contains(RunProgram(DefaultProgram with { Ruins = far }).Failures, f => f.Key == "ruin-areas" && f.Reason.StartsWith("RUIN-03 outside"));

        // RUIN-06 stands out on the reef flat: its own cell is offshore, and its landing on the shore is what counts
        var offshore = DefaultProgram.Ruins.Select(r => r.Id == "RUIN-06" ? Edit(r, "none (offshore)", "neighbour") : r).ToList();
        Assert.DoesNotContain("ruin-areas", Keys(RunProgram(DefaultProgram with { Ruins = offshore })));
        var farLanding = DefaultProgram.Ruins.Select(r => r.Id == "RUIN-06" ? Edit(r, "same", "other") : r).ToList();
        Assert.Contains("ruin-areas", Keys(RunProgram(DefaultProgram with { Ruins = farLanding })));
    }

    [Fact]
    public void Outstations_AllPlaced_AtMostTwoASector()
    {
        Assert.Contains("outstations", Keys(RunProgram(DefaultProgram with { Outstations = 1, OutstationsWanted = 2 })));
        Assert.Contains("outstations", Keys(RunProgram(DefaultProgram with { OutstationsMaxPerSector = 3 })));
        Assert.DoesNotContain("outstations", Keys(RunProgram(DefaultProgram with { Outstations = 8, OutstationsWanted = 8, OutstationsMaxPerSector = 2 })));
    }

    [Fact]
    public void FourLeyLines_AreRequired_ButAMissingSurveyPostOnlyWarns()
    {
        IslandValidation lines = RunProgram(DefaultProgram with { LeyLines = 3, SurveyPosts = 3 });
        Assert.Contains(lines.Failures, f => f.Key == "ley" && f.Reason == "3 of 4 lines");
        IslandValidation posts = RunProgram(DefaultProgram with { SurveyPosts = 3 });
        Assert.Equal(new[] { "survey" }, Keys(posts));
        Assert.True(posts.Passed);
    }

    [Fact]
    public void CentralAdministrationsFootprint_MustBeReservedOnDryGroundUnderNoCompound()
    {
        Assert.Contains(RunProgram(DefaultProgram with { HasAdm = false }).Failures, f => f.Key == "adm" && f.Reason == "no footprint");
        Assert.Contains("adm", Keys(RunProgram(DefaultProgram with { AdmWetCells = 3 })));
        Assert.Contains(RunProgram(DefaultProgram with { AdmUnder = ["depot"] }).Failures, f => f.Key == "adm" && f.Reason.EndsWith("under depot"));
    }

    [Fact]
    public void APlacementFailure_Fails_AndTheRaptorPenCountsWithThePaddocks()
    {
        Assert.Contains(RunProgram(DefaultProgram with { Placement = ["ley:crown: none of its sites were placed"] }).Failures, f => f.Key == "placement");
        IslandValidation pen = RunProgram(DefaultProgram with { RaptorPen = false });
        Assert.Contains(pen.Failures, f => f.Key == "paddocks" && f.Reason == "5 of 5 paddocks placed, no raptor pen");
    }

    // the step 24c establishing run (17 Nov 2026), pinned in step 24d; with the site program's checks since P4e
    // (SmallNoCliffs has no sea cliffs, so RUIN-05 can't be placed)
    [Theory]
    [InlineData("Default", "1,,")]
    [InlineData("Seed12", "1,,islets")]
    [InlineData("SmallNoCliffs", "0,ruins,")]
    [InlineData("CoolWet", "1,,islets")]
    public void GoldenIslands_MatchTheEstablishingRun(string name, string pinned)
    {
        Assert.Equal(pinned, IslandReport.ChecksRow(TestIslands.World(name).Validate()));
    }

    /// <summary>Prints each golden island's full validation as a row ready to paste. Always passes.</summary>
    [Fact]
    public void GoldenValidation_Print()
    {
        _output.WriteLine("// Validation rows for the golden islands.");
        _output.WriteLine("// Columns: " + IslandReport.ChecksHeader());
        foreach (string name in TestIslands.Cases.Keys)
            _output.WriteLine($"[\"{name}\"] = \"{IslandReport.ChecksRow(TestIslands.World(name).Validate())}\",");
        foreach (string name in TestIslands.Cases.Keys)
        {
            IslandValidation v = TestIslands.World(name).Validate();
            foreach (CheckResult r in v.Failures.Concat(v.Warnings)) _output.WriteLine($"// {name}: {r.Severity} {r}");
        }
    }
}
