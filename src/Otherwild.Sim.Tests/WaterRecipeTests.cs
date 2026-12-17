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
/// Step 2.3: the water a recipe takes. Hand recipes now use their <c>safe_water_ml</c> (before, only station jobs did). A
/// recipe's new <c>water</c> field says which water: <c>safe</c>, or <c>any</c>, which takes untreated water first. When it
/// isn't given, a recipe over heat takes any (it boils), and every other recipe safe. A cancelled job pours untreated
/// water back only where the water is untreated already, or into an empty container, never in with safe water.
/// </summary>
public class WaterRecipeTests
{
    private const string Island = "Default";
    private static readonly Lazy<FeatureIndex> Features = new(() => FeatureIndex.Build(TestIslands.World(Island)));
    private static readonly Lazy<RoomIndex> Rooms = new(() => RoomIndex.Build(TestIslands.World(Island)));

    private static readonly ContentId MixDrink = new("drinks:mix-rehydration-drink");
    private static readonly ContentId RinseParts = new("drinks:rinse-parts");
    private static readonly ContentId Drink = new("drinks:rehydration-drink");
    private static readonly ContentId CoconutWater = new("otherwild:coconut-water");
    private static readonly ContentId Copper = new("otherwild:copper-wire");

    private static readonly Loadout WithPack = new("tester", Skills.None, new[] { (OtherwildItems.Daypack, 1) });

    /// <summary>
    /// The repo's packs and a mod with two recipes that take water: a rehydration drink mixed by hand (safe water, the
    /// default without heat), and parts rinsed at the yard's electrical bench, which says it takes any water.
    /// </summary>
    private static readonly Lazy<ContentRegistry> WithDrinks = new(() =>
    {
        var mod = new InMemoryContentSource("mods")
            .Add("drinks/pack.yaml", TestPacks.Manifest("drinks", "[otherwild]"))
            .Add("drinks/items/rehydration-drink.yaml", TestPacks.Item("rehydration-drink"))
            .Add("drinks/recipes/mix-rehydration-drink.yaml",
                "schema: otherwild.content/v1\nkind: recipe\nid: mix-rehydration-drink\nname: Mix a Rehydration Drink\nhandler: process.transform\n"
                + "station: otherwild:hand\nduration_action_seconds: 30\nsafe_water_ml: 250\n"
                + "inputs:\n  - {item: otherwild:coconut-water, quantity: 1}\n"
                + "outputs:\n  - {item: rehydration-drink, quantity: 1}\n"
                + "requirements:\n  heat: none\n  power: none\n")
            .Add("drinks/recipes/rinse-parts.yaml",
                "schema: otherwild.content/v1\nkind: recipe\nid: rinse-parts\nname: Rinse Parts\nhandler: process.transform\n"
                + "station: otherwild:repair\nduration_action_seconds: 120\nsafe_water_ml: 250\nwater: any\n"
                + "inputs:\n  - {item: otherwild:copper-wire, quantity: 1}\n"
                + "outputs:\n  - {item: otherwild:insulator-ring, quantity: 1}\n"
                + "requirements:\n  heat: none\n  power: none\n");
        var folders = new[]
        {
            new PackFolder("built-in", new FileSystemContentSource(RepoContent.Packs), BuiltIn: true),
            new PackFolder("mods", mod),
        };
        ModLoadReport report = SimContent.LoadModSet(folders, new LoadOrder(new[] { "otherwild", "drinks" }));
        Assert.True(report.Succeeded, ModReportText.Write(report));
        Assert.Equal(PackStatus.Loaded, report.Find("drinks")?.Status);
        return report.Registry!;
    });

    private static RecipeDefinition Recipe(ContentId id) => WithDrinks.Value.Get<RecipeDefinition>(id.Value);

    private static Item Give(Simulation sim, Actor actor, ContentId kind, int? amount = null)
    {
        Item item = sim.CreateItem(kind, amount);
        Assert.True(sim.GiveItem(actor, item), $"couldn't give {kind}");
        return item;
    }

    private static void Do(Simulation sim, PlayerController drive, ActorAction action)
    {
        drive.Pending = action;
        sim.RunUntilInputNeeded();
    }

    // ---------- the field ----------

    /// <summary>A recipe loaded from the default pack's slice with these extra lines.</summary>
    private static ContentLoadResult LoadRecipe(string extra) =>
        TestPacks.LoadDefaultPack(TestPacks.Slice().Where(f => !f.Path.StartsWith("recipes/", StringComparison.Ordinal)).ToArray()
            .With(("recipes/r.yaml", TestPacks.Recipe("RCP-022", extra: extra))));

    private static RecipeDefinition RecipeWith(string extra)
    {
        ContentLoadResult result = LoadRecipe(extra);
        TestPacks.AssertLoads(result);
        return result.Registry!.Get<RecipeDefinition>("otherwild:RCP-022");
    }

    [Fact]
    public void ARecipesWater_IsSafeByDefault_AnyOverHeat_OrWhatItSays()
    {
        Assert.Equal("safe", RecipeWith("safe_water_ml: 250").Water);
        Assert.Equal("any", RecipeWith("safe_water_ml: 250\nrequirements: {heat: available}").Water);
        Assert.Equal("safe", RecipeWith("safe_water_ml: 250\nwater: safe\nrequirements: {heat: available}").Water);
        Assert.Equal("any", RecipeWith("safe_water_ml: 250\nwater: any").Water);
        Assert.True(RecipeWith("safe_water_ml: 250\nwater: any").TakesAnyWater);

        // the default pack's two cooking recipes take any water; nothing in it says water: yet
        Assert.Equal("any", TestContent.Registry.Get<RecipeDefinition>("otherwild:cook-wild-greens").Water);
        Assert.Equal("any", TestContent.Registry.Get<RecipeDefinition>("otherwild:make-coconut-fish-meal").Water);
        Assert.All(TestContent.Registry.All<RecipeDefinition>(), r => Assert.Equal(RecipeDefinition.DefaultWater(r.Heat), r.Water));
    }

    [Fact]
    public void AWaterLine_NeedsSafeWaterMl_AndOneOfTheTwoWords()
    {
        Assert.Contains("no safe_water_ml", TestPacks.AssertError(LoadRecipe("water: any"), DiagnosticCodes.BadValue).Message);
        TestPacks.AssertError(LoadRecipe("safe_water_ml: 250\nwater: boiled"), DiagnosticCodes.BadValue);
    }

    [Fact]
    public void SayingTheDefaultWater_KeepsTheFingerprint_SayingTheOtherChangesIt()
    {
        string Fingerprint(string extra)
        {
            ContentLoadResult result = LoadRecipe(extra);
            TestPacks.AssertLoads(result);
            return result.Registry!.Fingerprint;
        }

        const string overHeat = "safe_water_ml: 250\nrequirements: {heat: available}";
        Assert.Equal(Fingerprint(overHeat), Fingerprint(overHeat + "\nwater: any"));
        Assert.NotEqual(Fingerprint(overHeat), Fingerprint(overHeat + "\nwater: safe"));
        Assert.Equal(Fingerprint("safe_water_ml: 250"), Fingerprint("safe_water_ml: 250\nwater: safe"));
        Assert.NotEqual(Fingerprint("safe_water_ml: 250"), Fingerprint("safe_water_ml: 250\nwater: any"));
    }

    // ---------- by hand ----------

    /// <summary>Does its actions in order, then waits.</summary>
    private sealed class Script(params ActorAction[] actions) : IActorController
    {
        private readonly Queue<ActorAction> _queue = new(actions);

        public void Then(params ActorAction[] more)
        {
            foreach (ActorAction action in more)
                _queue.Enqueue(action);
        }

        public ActorAction? Decide(Actor self, Simulation sim) => _queue.Count > 0 ? _queue.Dequeue() : new WaitAction(500);
    }

    [Fact]
    public void ARehydrationDrink_TakesItsSafeWater_OrIsRefused()
    {
        var map = new WorldMap(40, 40);
        for (int y = 0; y < 40; y++)
            for (int x = 0; x < 40; x++)
                map.Cover[new TilePos(x, y)] = CoverType.Grass;
        map.Cover[new TilePos(9, 10)] = CoverType.ShallowWater;
        var sim = new Simulation(new WorldSession(WithDrinks.Value), map, seed: 7);
        var script = new Script();
        Actor you = sim.AddActor("You", '@', new TilePos(10, 10), Species.Human, script, loadout: WithPack);
        RecipeDefinition mix = Recipe(MixDrink);
        Assert.Contains(mix, sim.HandRecipes);
        Assert.Equal(RecipeDefinition.SafeWater, mix.Water);

        Give(sim, you, CoconutWater, 1);
        Item canteen = Give(sim, you, OtherwildItems.Canteen);
        script.Then(new FillAction(canteen.Id, Direction.West)); // full, untreated
        sim.RunUntil(sim.CurrentTick + 2000);
        Assert.True(canteen.Unsafe);

        // only untreated water: refused, and trying changes nothing
        Assert.Equal("you need 250 ml of safe water: boil some, or treat it", sim.ProcessRefusal(you, mix));
        script.Then(new ProcessAction(MixDrink));
        sim.RunUntil(sim.CurrentTick + 4000);
        Assert.Equal((0, 1, 1500), (you.Inventory.Count(Drink), you.Inventory.Count(CoconutWater), canteen.Amount));

        // with safe water: it takes 250 ml of it, and leaves the untreated water alone
        Item bottle = Give(sim, you, OtherwildItems.WaterBottle); // clean, from the store
        int full = bottle.Amount;
        Assert.Null(sim.ProcessRefusal(you, mix));
        script.Then(new ProcessAction(MixDrink));
        sim.RunUntil(sim.CurrentTick + 4000);
        Assert.Equal((1, 0), (you.Inventory.Count(Drink), you.Inventory.Count(CoconutWater)));
        Assert.Equal(full - 250, bottle.Amount);
        Assert.False(bottle.Unsafe);
        Assert.Equal(1500, canteen.Amount);
        Assert.True(canteen.Unsafe);
    }

    // ---------- at a bench, saved, cancelled ----------

    private static Simulation Restore(byte[] saved, PlayerController drive) =>
        ExpeditionSnapshot.Restore(new WorldSession(WithDrinks.Value), ExpeditionSnapshot.Read(saved), TestIslands.World(Island),
            TestIslands.Chunker(Island), drive, Features.Value);

    /// <summary>
    /// A save with one carried item's water marked untreated. There's no stream at the yard to fill from, and a test can't
    /// set it, so the save says it instead.
    /// </summary>
    private static byte[] MarkUntreated(byte[] saved, int itemId)
    {
        JsonNode root;
        using (var gzip = new GZipStream(new MemoryStream(saved), CompressionMode.Decompress))
            root = JsonNode.Parse(gzip) ?? throw new InvalidOperationException("an empty save");
        JsonObject item = FindItem(root, $"inst:{itemId}") ?? throw new InvalidOperationException($"no item {itemId} in the save");
        item["unsafe"] = true;
        using var packed = new MemoryStream();
        using (var gzip = new GZipStream(packed, CompressionLevel.Optimal, leaveOpen: true))
            gzip.Write(Encoding.UTF8.GetBytes(root.ToJsonString()));
        return packed.ToArray();
    }

    private static JsonObject? FindItem(JsonNode? node, string id) => node switch
    {
        JsonObject o when o["id"] is JsonValue v && v.TryGetValue(out string? text) && text == id => o,
        JsonObject o => o.Select(kv => FindItem(kv.Value, id)).FirstOrDefault(found => found is not null),
        JsonArray a => a.Select(n => FindItem(n, id)).FirstOrDefault(found => found is not null),
        _ => null,
    };

    [Fact]
    public void ACancelledJob_NeverPoursUntreatedWaterIntoASafeContainer_AndTheSplitIsSaved()
    {
        IndexedRoom room = Rooms.Value.Rooms.First(r => r.Kind == "yard" && r.Name == "Electrical bench");
        var drive = new PlayerController();
        Simulation sim = IslandExpedition.Start(new WorldSession(WithDrinks.Value), TestIslands.World(Island), TestIslands.Chunker(Island),
            new IslandStart((room.X0 + room.X1) / 2.0 + 0.5, (room.Y0 + room.Y1) / 2.0 + 0.5, RunSeed: 9), drive, Features.Value);
        sim.RunUntilInputNeeded();
        string station = Simulation.RoomStation(room);
        Actor first = sim.Actors.Single();
        Give(sim, first, Copper, 1);
        int canteenId = Give(sim, first, OtherwildItems.Canteen, 250).Id;  // to be untreated
        int bottleId = Give(sim, first, OtherwildItems.WaterBottle, 500).Id; // safe, half full

        var drive2 = new PlayerController();
        Simulation back = Restore(MarkUntreated(ExpeditionSnapshot.Save(sim.Session), canteenId), drive2);
        Actor you = back.Actors.Single();
        Item canteen = you.Inventory.Find(canteenId)!, bottle = you.Inventory.Find(bottleId)!;
        Assert.True(canteen.Unsafe);
        Assert.False(bottle.Unsafe);
        Assert.Equal(RecipeDefinition.AnyWater, Recipe(RinseParts).Water);
        Assert.Equal(750, back.WaterCarriedFor(you, Recipe(RinseParts)));

        // it takes the untreated water first: all of the canteen's, none of the bottle's
        Do(back, drive2, new StartJobAction(RinseParts, station));
        StationJob job = Assert.Single(back.Jobs);
        Assert.Equal((250, 250), (job.WaterMl, job.UntreatedWaterMl));
        Assert.Equal((0, 500), (canteen.Amount, bottle.Amount));
        Assert.False(canteen.Unsafe); // drawn empty: nothing left in it to be bad

        // saved half done, the untreated share with it
        var drive3 = new PlayerController();
        Simulation again = Restore(ExpeditionSnapshot.Save(back.Session), drive3);
        Assert.Equal(250, Assert.Single(again.Jobs).UntreatedWaterMl);
        Assert.Equal(back.ComputeStateHash(), again.ComputeStateHash());
        Assert.Equal(ExpeditionSnapshot.ToJson(back.Session), ExpeditionSnapshot.ToJson(again.Session));
        Assert.Contains("\"untreatedWater\": 250", ExpeditionSnapshot.ToJson(again.Session));

        // cancelled: the untreated water goes into the empty canteen, not the bottle of safe water with room for it
        Actor them = again.Actors.Single();
        Do(again, drive3, new CancelJobAction(station));
        Assert.Empty(again.Jobs);
        Item canteenAgain = them.Inventory.Find(canteenId)!, bottleAgain = them.Inventory.Find(bottleId)!;
        Assert.Equal((250, true), (canteenAgain.Amount, canteenAgain.Unsafe));
        Assert.Equal((500, false), (bottleAgain.Amount, bottleAgain.Unsafe));
        Assert.Equal(1, them.Inventory.Count(Copper));
    }
}
