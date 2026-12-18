using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using Otherwild.Content;
using Otherwild.Sim.Actors;
using Otherwild.Sim.Events;
using Otherwild.Sim.Snapshots;
using Otherwild.Sim.World;
using Otherwild.Sim.World.Generation;
using Xunit;

namespace Otherwild.Sim.Tests;

/// <summary>
/// P5a: the island's resource sources. Where the plan puts them (by terrain, the camp's by the coastal service yard,
/// salvage in its rooms, never in a compound), the spot each is gathered at, gathering (yields, tools, reach, nothing
/// changed by a refusal), renewal by the clock and by storms, and saving what's been taken.
/// </summary>
public class SourceTests
{
    private const string Island = "Default";

    private static readonly ContentId Hatchet = new("otherwild:hatchet");

    private static readonly Lazy<FeatureIndex> Features = new(() => FeatureIndex.Build(TestIslands.World(Island)));

    private static readonly Lazy<SourceLedger> Plan = new(() => SourcePlan.Build(TestIslands.World(Island), TestContent.Registry));

    private static IEnumerable<SourceInstance> OfKind(SourceLedger ledger, string local) =>
        ledger.All.Where(s => s.Kind.Id.Local == local);

    // ---------- the plan ----------

    [Fact]
    public void ThePlan_IsTheSameEveryTime()
    {
        SourceLedger again = SourcePlan.Build(TestIslands.World(Island), TestContent.Registry);
        Assert.Equal(Plan.Value.All.Select(s => (s.Id, s.AnchorX, s.AnchorY, s.Spot)), again.All.Select(s => (s.Id, s.AnchorX, s.AnchorY, s.Spot)));
    }

    [Fact]
    public void EveryKindIsPlaced_WithWorldInstanceIds()
    {
        IslandWorld world = TestIslands.World(Island);
        string prefix = $"wi:{world.Params.Seed:x8}:g2:source.";
        // the instance IDs keep the kinds' old catalog codes, so step 2.5's rename changed none (SourcePlan's keys)
        foreach (var (local, key) in new[]
        {
            ("coconut-palm-stand", "SRC-004"), ("vine-thicket", "SRC-005"), ("beach-driftwood-line", "SRC-006"), ("dry-forest-understory", "SRC-007"),
            ("edible-greens-patch", "SRC-009"), ("reef-fishing-ground", "SRC-011"), ("disabled-lab-electronics", "SRC-023"), ("dock-cargo-residue", "SRC-036"),
        })
        {
            var placed = OfKind(Plan.Value, local).ToList();
            Assert.True(placed.Count > 0, $"No {local} on {Island}.");
            for (int slot = 0; slot < placed.Count; slot++)
                Assert.Equal($"{prefix}{key}:{slot}", placed[slot].Id);
        }
        Assert.Equal(Plan.Value.Count, Plan.Value.All.Select(s => s.Id).Distinct().Count());
        Assert.All(Plan.Value.All, s => Assert.Same(s, Plan.Value.Find(s.Id)));
        Assert.All(Plan.Value.All, s => Assert.True(s.Full));
    }

    [Fact]
    public void TheCampsSet_IsByTheCoastalServiceYard()
    {
        IslandWorld world = TestIslands.World(Island);
        Site yard = world.Works.Sites.Single(s => s.Kind == "yard");
        foreach (var (local, within) in new[] { ("coconut-palm-stand", 3000.0), ("beach-driftwood-line", 3000.0), ("vine-thicket", 4000.0), ("edible-greens-patch", 4000.0), ("reef-fishing-ground", 5000.0), ("dry-forest-understory", 3000.0) })
        {
            SourceInstance first = OfKind(Plan.Value, local).First();
            double d = Math.Sqrt((first.AnchorX - yard.X) * (first.AnchorX - yard.X) + (first.AnchorY - yard.Y) * (first.AnchorY - yard.Y));
            Assert.True(d < within + 60, $"{local}:0 is {d:0} m from the yard.");
        }
    }

    [Fact]
    public void NaturalSources_StayOutOfCompoundsAndPaddocks_AndApart()
    {
        IslandWorks works = TestIslands.Works(Island);
        foreach (SourceInstance s in Plan.Value.All.Where(s => s.Terrain != SourceTerrain.Indoor))
        {
            Assert.All(works.Sites, site =>
                Assert.True(Math.Sqrt((s.AnchorX - site.X) * (s.AnchorX - site.X) + (s.AnchorY - site.Y) * (s.AnchorY - site.Y)) > site.R,
                    $"{s} is inside {site.Name}."));
            Assert.Null(s.Spot); // found on the ground when its chunk loads
        }
        foreach (var kind in Plan.Value.All.Where(s => s.Terrain != SourceTerrain.Indoor).GroupBy(s => s.Kind.Id))
        {
            var list = kind.ToList();
            for (int a = 0; a < list.Count; a++)
                for (int b = a + 1; b < list.Count; b++)
                    Assert.True(Math.Abs(list[a].AnchorX - list[b].AnchorX) + Math.Abs(list[a].AnchorY - list[b].AnchorY) > 500,
                        $"{list[a]} and {list[b]} are too close.");
        }
    }

    [Fact]
    public void Salvage_IsInRooms_WithItsSpot()
    {
        RoomIndex rooms = RoomIndex.Build(TestIslands.World(Island));
        foreach (SourceInstance s in Plan.Value.All.Where(s => s.Terrain == SourceTerrain.Indoor))
        {
            Assert.True(s.Finite);
            Assert.NotNull(s.Spot);
            Assert.NotNull(rooms.At(s.Spot.Value.X, s.Spot.Value.Y));
        }
        // one of each at the coastal service yard
        Assert.Contains(Plan.Value.All, s => s.Kind.Id.Local == "disabled-lab-electronics" && Inside(s, "yard"));
        Assert.Contains(Plan.Value.All, s => s.Kind.Id.Local == "dock-cargo-residue" && Inside(s, "yard"));
    }

    private static bool Inside(SourceInstance s, string siteKind)
    {
        Site site = TestIslands.Works(Island).Sites.First(t => t.Kind == siteKind);
        return Math.Sqrt((s.AnchorX - site.X) * (s.AnchorX - site.X) + (s.AnchorY - site.Y) * (s.AnchorY - site.Y)) <= site.R;
    }

    // ---------- on the island ----------

    /// <summary>An expedition landing at an island point.</summary>
    private static (Simulation Sim, PlayerController Drive, Actor You) Land(double x, double y)
    {
        var drive = new PlayerController();
        Simulation sim = IslandExpedition.Start(TestContent.NewSession(), TestIslands.World(Island), TestIslands.Chunker(Island),
            new IslandStart(x, y, RunSeed: 5), drive, Features.Value);
        sim.RunUntilInputNeeded();
        return (sim, drive, sim.Actors.Single());
    }

    private static void Do(Simulation sim, PlayerController drive, ActorAction action)
    {
        drive.Pending = action;
        sim.RunUntilInputNeeded();
    }

    /// <summary>The camp's palms: their spot (found on a first landing), and an expedition landed on it.</summary>
    private static (Simulation Sim, PlayerController Drive, Actor You, SourceInstance Palms) AtThePalms()
    {
        SourceInstance planned = OfKind(Plan.Value, "coconut-palm-stand").First();
        var (first, _, _) = Land(planned.AnchorX, planned.AnchorY);
        TilePos? spot = first.SpotOf(first.Sources!.Find(planned.Id)!);
        Assert.True(spot.HasValue, $"{planned} has no spot.");
        var (x, y) = first.ToIsland(spot!.Value);
        var (sim, drive, you) = Land(x + 0.5, y + 0.5);
        SourceInstance palms = sim.Sources!.Find(planned.Id)!;
        TilePos? spotHere = sim.SpotOf(palms);
        Assert.True(spotHere.HasValue, $"{palms} has no spot.");
        TilePos at = spotHere!.Value;
        Assert.True(Math.Max(Math.Abs(at.X - you.Position.X), Math.Abs(at.Y - you.Position.Y)) <= 1, "The survivor didn't land by the palms.");
        return (sim, drive, you, palms);
    }

    [Fact]
    public void ASpot_IsOnFittingGround_AndTheSameFromAnotherWindow()
    {
        SourceInstance planned = OfKind(Plan.Value, "coconut-palm-stand").First();
        var (sim, _, _) = Land(planned.AnchorX, planned.AnchorY);
        SourceInstance palms = sim.Sources!.Find(planned.Id)!;
        TilePos? spotHere = sim.SpotOf(palms);
        Assert.True(spotHere.HasValue, $"{palms} has no spot.");
        TilePos at = spotHere!.Value;
        Cover ground = sim.Session.Island!.GroundAt(at);
        Assert.Contains(ground, new[] { Cover.Beach, Cover.Grass, Cover.Scrub, Cover.TallGrass, Cover.Sparse });
        Assert.Contains(sim.SourcesOnMap(), s => s.Source == palms && s.At == at);
        Assert.Same(palms, sim.SourceAt(at));

        // landing 100 m away puts the window elsewhere; the spot is the same island tile
        var (other, _, _) = Land(planned.AnchorX + 100, planned.AnchorY);
        SourceInstance again = other.Sources!.Find(planned.Id)!;
        if (other.SpotOf(again) is { } there)
            Assert.Equal(sim.ToIsland(at), other.ToIsland(there));
    }

    [Fact]
    public void Gathering_NeedsTheTool_AndARefusalChangesNothing()
    {
        var (sim, drive, you, palms) = AtThePalms();
        Assert.False(you.Inventory.Has(Hatchet));
        string? refused = null;
        sim.Session.Observe(ObserverStage.Projections, e => { if (e.Payload is MoveBlockedPayload blocked) refused = blocked.Reason; });
        int carried = you.Inventory.All.Count();
        int made = sim.Items.Made;
        Do(sim, drive, new GatherAction(palms.Index));
        Assert.Equal("you need a hatchet for that", refused);
        Assert.Equal(palms.Kind.MaxBatches, palms.Batches);
        Assert.Equal(0, palms.Harvests);
        Assert.Equal(carried, you.Inventory.All.Count());
        Assert.Equal(made, sim.Items.Made);
    }

    [Fact]
    public void Gathering_GivesYieldsWithinBounds_AndTakesABatch()
    {
        var (sim, drive, you, palms) = AtThePalms();
        Assert.True(sim.GiveItem(you, sim.CreateItem(Hatchet)));
        var got = new List<(SourceInstance Source, IReadOnlyList<GatheredYield> Yield)>();
        sim.ResourceGathered += (who, source, harvested, _) => { Assert.Same(you, who); got.Add((source, harvested)); };
        var types = new List<string>();
        sim.Session.Observe(ObserverStage.Projections, e => types.Add(e.Type));
        long start = sim.CurrentTick;

        Do(sim, drive, new GatherAction(palms.Index));

        var (source, harvest) = Assert.Single(got);
        Assert.Same(palms, source);
        Assert.Contains(ResourceGatheredPayload.TypeName, types);
        Assert.Equal(palms.Kind.MaxBatches - 1, palms.Batches);
        Assert.Equal(1, palms.Harvests);
        Assert.True(palms.RenewDue > start);
        Assert.NotEmpty(harvest);
        foreach (GatheredYield y in harvest)
        {
            YieldRange line = palms.Kind.Yields.Single(l => l.Item == y.Kind);
            Assert.InRange(y.Count, Math.Max(1, line.Min), line.Max);
        }
        // what was gathered is carried (or lies at the survivor's feet when there's no room)
        int carriedOrLying(ContentId kind) =>
            you.Inventory.All.Where(i => i.Kind == kind).Sum(i => i.Def.Stacks ? i.Amount : 1)
            + sim.ItemsAt(you.Position).Select(w => w.Item).Where(i => i.Kind == kind).Sum(i => i.Def.Stacks ? i.Amount : 1);
        foreach (GatheredYield y in harvest)
            Assert.Equal(y.Count, carriedOrLying(y.Kind));
        Assert.True(sim.CurrentTick - start >= palms.Kind.DurationTicks, "Gathering took no time.");
    }

    [Fact]
    public void AnEmptySource_RefusesUntilItRenews()
    {
        var (sim, drive, you, palms) = AtThePalms();
        Assert.True(sim.GiveItem(you, sim.CreateItem(Hatchet)));
        for (int i = 0; i < palms.Kind.MaxBatches; i++)
            Do(sim, drive, new GatherAction(palms.Index));
        Assert.Equal(0, palms.Batches);
        Assert.Equal($"the {palms.Called} has been picked clean for now", sim.GatherRefusal(you, palms));
        int harvests = palms.Harvests;
        Do(sim, drive, new GatherAction(palms.Index));
        Assert.Equal(harvests, palms.Harvests);
    }

    [Fact]
    public void TheClockRule_GivesABatchBack_WhenItsTimeComes()
    {
        var (sim, drive, you, palms) = AtThePalms();
        Assert.True(sim.GiveItem(you, sim.CreateItem(Hatchet)));
        Do(sim, drive, new GatherAction(palms.Index));
        Do(sim, drive, new GatherAction(palms.Index));
        long due = palms.RenewDue;
        long interval = palms.Kind.RenewEveryGameHours * WorldClock.TicksPerGameHour;
        Assert.False(Simulation.RenewHour(palms, due - 1, storm: false));
        Assert.True(Simulation.RenewHour(palms, due, storm: false));
        Assert.Equal(palms.Kind.MaxBatches - 1, palms.Batches);
        Assert.Equal(due + interval, palms.RenewDue);
        Assert.True(Simulation.RenewHour(palms, due + interval, storm: false));
        Assert.True(palms.Full);
        Assert.Equal(0, palms.RenewDue);
        Assert.False(Simulation.RenewHour(palms, due + 2 * interval, storm: false));
    }

    [Fact]
    public void TheStormRule_CountsOnlyStormHours()
    {
        SourceInstance planned = OfKind(Plan.Value, "beach-driftwood-line").First();
        var (first, _, _) = Land(planned.AnchorX, planned.AnchorY);
        TilePos? spot = first.SpotOf(first.Sources!.Find(planned.Id)!);
        Assert.True(spot.HasValue, $"{planned} has no spot.");
        var (x, y) = first.ToIsland(spot!.Value);
        var (sim, drive, you) = Land(x + 0.5, y + 0.5);
        SourceInstance wood = sim.Sources!.Find(planned.Id)!;
        Assert.True(wood.StormDriven);
        Assert.True(sim.GiveItem(you, sim.CreateItem(Hatchet)));
        Do(sim, drive, new GatherAction(wood.Index));
        Assert.Equal(wood.Kind.MaxBatches - 1, wood.Batches);
        Assert.Equal(0, wood.RenewDue);

        int hours = wood.Kind.RenewEveryGameHours;
        for (int h = 0; h < 3 * hours; h++)
            Assert.False(Simulation.RenewHour(wood, h * WorldClock.TicksPerGameHour, storm: false));
        for (int h = 1; h < hours; h++)
            Assert.False(Simulation.RenewHour(wood, h * WorldClock.TicksPerGameHour, storm: true));
        Assert.True(Simulation.RenewHour(wood, hours * WorldClock.TicksPerGameHour, storm: true));
        Assert.True(wood.Full);
        Assert.Equal(0, wood.StormMinutes);
    }

    [Fact]
    public void Salvage_NeverRenews()
    {
        SourceInstance salvage = Plan.Value.All.First(s => s.Finite);
        Assert.False(salvage.Renews);
        Assert.False(Simulation.RenewHour(salvage, 1_000_000_000, storm: true));
    }

    // ---------- saving ----------

    [Fact]
    public void ASave_KeepsWhatsBeenTaken_AndTheClockThenRenewsIt()
    {
        var (sim, drive, you, palms) = AtThePalms();
        Assert.True(sim.GiveItem(you, sim.CreateItem(Hatchet)));
        Do(sim, drive, new GatherAction(palms.Index));
        ulong hash = sim.ComputeStateHash();
        byte[] saved = ExpeditionSnapshot.Save(sim.Session);

        var replay = new PlayerController();
        Simulation back = Restore(saved, replay);
        SourceInstance again = back.Sources!.Find(palms.Id)!;
        Assert.Equal(palms.Batches, again.Batches);
        Assert.Equal(palms.Harvests, again.Harvests);
        Assert.Equal(palms.RenewDue, again.RenewDue);
        Assert.Equal(hash, back.ComputeStateHash());
        Assert.Equal(ExpeditionSnapshot.ToJson(sim.Session), ExpeditionSnapshot.ToJson(back.Session));

        // the same save with the palms due back within the hour: an hour's wait brings their batch back, and says so
        byte[] soon = Repack(saved, doc =>
        {
            var changed = doc["state"]!["sources"]!["changed"]!.AsArray();
            JsonObject entry = changed.Select(n => n!.AsObject()).Single(n => (string)n["id"]! == palms.Id);
            entry["renewDue"] = (long)doc["clock"]!["tick"]! + 30 * WorldClock.TicksPerGameMinute;
        });
        var drive2 = new PlayerController();
        Simulation later = Restore(soon, drive2);
        SourceInstance palms2 = later.Sources!.Find(palms.Id)!;
        var renewed = new List<string>();
        later.Session.Observe(ObserverStage.Projections, e => { if (e.Payload is SourceRenewedPayload) renewed.Add(e.Type); });
        Do(later, drive2, new WaitAction((int)(2 * WorldClock.TicksPerGameHour)));
        Assert.Equal(palms2.Kind.MaxBatches, palms2.Batches);
        Assert.Equal(new[] { "ecology.fruit_cycle" }, renewed);
    }

    [Fact]
    public void ASave_NamingASourceThisIslandHasnt_IsRefused()
    {
        var (sim, drive, you, palms) = AtThePalms();
        Assert.True(sim.GiveItem(you, sim.CreateItem(Hatchet)));
        Do(sim, drive, new GatherAction(palms.Index));
        byte[] bad = Repack(ExpeditionSnapshot.Save(sim.Session), doc =>
            doc["state"]!["sources"]!["changed"]![0]!["id"] = "wi:00000000:g2:source.SRC-004:999");
        Assert.Throws<SnapshotRefusedException>(() => Restore(bad, new PlayerController()));
    }

    private static Simulation Restore(byte[] saved, PlayerController drive)
    {
        ExpeditionSave save = ExpeditionSnapshot.Read(saved);
        return ExpeditionSnapshot.Restore(TestContent.NewSession(), save, TestIslands.World(Island), TestIslands.Chunker(Island), drive, Features.Value);
    }

    private static byte[] Repack(byte[] saved, Action<JsonObject> change)
    {
        using var input = new GZipStream(new MemoryStream(saved), CompressionMode.Decompress);
        using var text = new MemoryStream();
        input.CopyTo(text);
        var doc = (JsonObject)JsonNode.Parse(text.ToArray())!;
        change(doc);
        using var output = new MemoryStream();
        using (var gzip = new GZipStream(output, CompressionLevel.Fastest, leaveOpen: true))
            gzip.Write(Encoding.UTF8.GetBytes(doc.ToJsonString()));
        return output.ToArray();
    }
}
