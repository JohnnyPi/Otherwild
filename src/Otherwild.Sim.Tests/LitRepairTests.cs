using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using Otherwild.Content;
using Otherwild.Sim.Actors;
using Otherwild.Sim.ContentIntegration;
using Otherwild.Sim.Snapshots;
using Otherwild.Sim.Tests.ContentLibrary;
using Otherwild.Sim.World;
using Otherwild.Sim.World.Generation;
using Xunit;

namespace Otherwild.Sim.Tests;

/// <summary>
/// Step 1.1: a lit light handed to a repair job. It used to stay lit inside the job, out of every place a save looks for
/// lit items, so the save it made was refused on load. Now it goes out when it's handed over, and a save made before the
/// fix (a lit item in a job) loads too. No default recipe repairs a light, so a small mod adds one, as a modder might.
/// </summary>
public class LitRepairTests
{
    private const string Island = "Default";
    private static readonly Lazy<FeatureIndex> Features = new(() => FeatureIndex.Build(TestIslands.World(Island)));
    private static readonly Lazy<RoomIndex> Rooms = new(() => RoomIndex.Build(TestIslands.World(Island)));
    private static readonly ContentId LampService = new("lamps:service-headlamp");
    private static readonly ContentId FibreTape = new("otherwild:conductive-tape");

    /// <summary>The repo's packs and a mod whose recipe services a headlamp at the yard's electrical bench.</summary>
    private static readonly Lazy<ContentRegistry> WithLampService = new(() =>
    {
        var mod = new InMemoryContentSource("mods")
            .Add("lamps/pack.yaml", "schema: otherwild.pack/v1\nid: lamps\nversion: 1.0.0\ndependencies: [otherwild]\ncontent_roots: [recipes]\n")
            .Add("lamps/recipes/service-headlamp.yaml",
                "schema: otherwild.content/v1\nkind: recipe\nid: service-headlamp\nname: Service a Headlamp\nhandler: process.repair\n"
                + "station: otherwild:repair\nduration_action_seconds: 120\n"
                + "inputs:\n  - item: otherwild:conductive-tape\n    quantity: 1\n    mode: consume\n"
                + "targets:\n  - item: otherwild:headlamp\n    quantity: 1\n"
                + "requirements:\n  heat: none\n  power: none\n");
        var folders = new[]
        {
            new PackFolder("built-in", new FileSystemContentSource(RepoContent.Packs), BuiltIn: true),
            new PackFolder("mods", mod),
        };
        ModLoadReport report = SimContent.LoadModSet(folders, new LoadOrder(new[] { "otherwild", "lamps" }));
        Assert.True(report.Succeeded, ModReportText.Write(report));
        return report.Registry!;
    });

    private static (Simulation Sim, PlayerController Drive, Actor You, string Bench) AtTheElectricalBench()
    {
        IndexedRoom room = Rooms.Value.Rooms.First(r => r.Kind == "yard" && r.Name == "Electrical bench");
        var drive = new PlayerController();
        Simulation sim = IslandExpedition.Start(new WorldSession(WithLampService.Value), TestIslands.World(Island), TestIslands.Chunker(Island),
            new IslandStart((room.X0 + room.X1) / 2.0 + 0.5, (room.Y0 + room.Y1) / 2.0 + 0.5, RunSeed: 9), drive, Features.Value);
        sim.RunUntilInputNeeded();
        Actor you = sim.Actors.Single();
        Assert.Equal(room.Id, sim.RoomAt(you.Position)?.Id);
        return (sim, drive, you, Simulation.RoomStation(room));
    }

    private static void Do(Simulation sim, PlayerController drive, ActorAction action)
    {
        drive.Pending = action;
        sim.RunUntilInputNeeded();
    }

    private static Item Give(Simulation sim, Actor actor, ContentId kind, int? amount = null)
    {
        Item item = sim.CreateItem(kind, amount);
        Assert.True(sim.GiveItem(actor, item), $"couldn't give {kind}");
        return item;
    }

    /// <summary>A lit headlamp, worn and now damaged, and the tape to service it: ready to hand to the bench.</summary>
    private static Item LitDamagedHeadlamp(Simulation sim, PlayerController drive, Actor you)
    {
        Item lamp = Give(sim, you, OtherwildItems.Headlamp);
        Give(sim, you, FibreTape, 2);
        Do(sim, drive, new UseItemAction(lamp.Id)); // switched on while it's good: a damaged light may not come on
        Assert.True(lamp.Lit);
        Assert.Contains(lamp, sim.LitItems);
        sim.SetItemCondition(lamp, 25);
        return lamp;
    }

    private static Simulation Restore(byte[] saved, PlayerController drive) =>
        ExpeditionSnapshot.Restore(new WorldSession(WithLampService.Value), ExpeditionSnapshot.Read(saved),
            TestIslands.World(Island), TestIslands.Chunker(Island), drive, Features.Value);

    [Fact]
    public void ALitHeadlampHandedToARepair_GoesOut_AndTheSaveLoads()
    {
        var (sim, drive, you, bench) = AtTheElectricalBench();
        int litBefore = sim.Lights.Count(l => l.On);
        Item lamp = LitDamagedHeadlamp(sim, drive, you);
        Assert.Equal(litBefore + 1, sim.Lights.Count(l => l.On));
        var switched = new List<(Item Item, bool Lit)>();
        sim.ItemLightSwitched += (_, item, lit) => switched.Add((item, lit));

        Do(sim, drive, new StartJobAction(LampService, bench, lamp.Id));
        StationJob job = Assert.Single(sim.Jobs);
        Assert.Same(lamp, job.Repairing);
        Assert.False(lamp.Lit);
        Assert.DoesNotContain(lamp, sim.LitItems);
        Assert.Equal(litBefore, sim.Lights.Count(l => l.On));
        Assert.Equal((lamp, false), Assert.Single(switched)); // you switch it off as you hand it over

        // the save mid-job loads, and plays on the same
        var drive2 = new PlayerController();
        Simulation back = Restore(ExpeditionSnapshot.Save(sim.Session), drive2);
        Assert.Equal(sim.ComputeStateHash(), back.ComputeStateHash());
        Assert.Equal(ExpeditionSnapshot.ToJson(sim.Session), ExpeditionSnapshot.ToJson(back.Session));

        // the job finishes on both sides alike; the lamp comes back unlit, a band up, and switches on again
        Do(sim, drive, new WaitAction((int)job.NeedTicks + 500));
        Do(back, drive2, new WaitAction((int)job.NeedTicks + 500));
        Do(sim, drive, new CollectJobAction(bench));
        Do(back, drive2, new CollectJobAction(bench));
        Assert.Equal(sim.ComputeStateHash(), back.ComputeStateHash());
        Item again = back.Actors.Single().Inventory.Find(lamp.Id)!;
        Assert.Equal((60, false), (again.Condition, again.Lit));
        Do(back, drive2, new UseItemAction(again.Id));
        Assert.True(again.Lit);
    }

    [Fact]
    public void ASaveFromBeforeTheFix_WithALitItemInAJob_Loads()
    {
        var (sim, drive, you, bench) = AtTheElectricalBench();
        Item lamp = LitDamagedHeadlamp(sim, drive, you);
        Do(sim, drive, new StartJobAction(LampService, bench, lamp.Id));
        Assert.Single(sim.Jobs);

        // as an older build saved it: the lamp still lit inside the job, and listed among the lit items
        byte[] old = Repack(ExpeditionSnapshot.Save(sim.Session), doc =>
        {
            JsonObject state = doc["state"]!.AsObject();
            state["jobs"]![0]!["target"]!["lit"] = true;
            state["lights"]!["litItems"]!.AsArray().Add($"inst:{lamp.Id}"); // as SnapshotJson.InstanceId writes it
        });
        var drive2 = new PlayerController();
        Simulation back = Restore(old, drive2);
        Item inJob = Assert.Single(back.Jobs).Repairing!;
        Assert.Equal(lamp.Id, inJob.Id);
        Assert.True(inJob.Lit);
        Assert.Same(inJob, Assert.Single(back.LitItems));

        // it shines nowhere from inside the job, and that game saves and loads again
        int lit = back.Lights.Count(l => l.On);
        Do(back, drive2, new WaitAction(500));
        Assert.Equal(lit, back.Lights.Count(l => l.On));
        Simulation again = Restore(ExpeditionSnapshot.Save(back.Session), new PlayerController());
        Assert.Equal(back.ComputeStateHash(), again.ComputeStateHash());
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
