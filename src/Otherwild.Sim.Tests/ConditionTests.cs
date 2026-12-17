using Otherwild.Content;
using Otherwild.Sim.Actors;
using Otherwild.Sim.ContentIntegration;
using Otherwild.Sim.Snapshots;
using Otherwild.Sim.World;
using Otherwild.Sim.World.Generation;
using Xunit;

namespace Otherwild.Sim.Tests;

/// <summary>
/// P5c: gear condition. Bands by the number (good, worn, damaged, failing) and broken as a state that low condition rolls
/// into with use; failures now and then while damaged; wear by action, material and what it works against; repair one
/// band a job, the same item, longer from lower; found gear aged by its facility's state, each kind at its own rate; and
/// all of it saved.
/// </summary>
public class ConditionTests
{
    private static readonly ContentId RadioService = new("otherwild:service-radio-contacts");
    private static readonly ContentId ToolService = new("otherwild:service-hand-tool");
    private static readonly ContentId Fillet = new("otherwild:fillet-reef-fish");
    private static readonly ContentId ReefFish = new("otherwild:reef-fish");
    private static readonly ContentId Hatchet = new("otherwild:hatchet");
    private static readonly ContentId Meter = new("otherwild:multimeter");
    private static readonly ContentId Iron = new("otherwild:soldering-iron");
    private static readonly ContentId Copper = new("otherwild:copper-wire");
    private static readonly ContentId FibreTape = new("otherwild:conductive-tape");
    private static readonly ContentId Rag = new("otherwild:rag");
    private static readonly ContentId ToolKit = new("otherwild:tool-kit");

    private const string Island = "Default";

    private static readonly Lazy<FeatureIndex> Features = new(() => FeatureIndex.Build(TestIslands.World(Island)));
    private static readonly Lazy<RoomIndex> Rooms = new(() => RoomIndex.Build(TestIslands.World(Island)));

    private static readonly Loadout WithPack = new("tester", Skills.None, new[] { (OtherwildItems.Daypack, 1) });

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

    private static long Seconds(int s) => s * 100L;

    private static RecipeDefinition Recipe(ContentId id) => TestContent.Registry.Get<RecipeDefinition>(id.Value);

    private static Item Give(Simulation sim, Actor actor, ContentId kind, int? amount = null)
    {
        Item item = sim.CreateItem(kind, amount);
        Assert.True(sim.GiveItem(actor, item), $"couldn't give {kind}");
        return item;
    }

    private static (Simulation Sim, Actor You, Script Do) OnAField(CoverType cover = CoverType.Grass)
    {
        var map = new WorldMap(40, 40);
        for (int y = 0; y < 40; y++)
            for (int x = 0; x < 40; x++)
                map.Cover[new TilePos(x, y)] = cover;
        var sim = new Simulation(TestContent.NewSession(), map, seed: 11);
        var script = new Script();
        Actor you = sim.AddActor("You", '@', new TilePos(10, 10), Species.Human, script, loadout: WithPack);
        return (sim, you, script);
    }

    // ---------- the rules ----------

    [Fact]
    public void TheBands_GoByTheNumber_AndBrokenIsAState()
    {
        Assert.Equal(ConditionBand.Good, ConditionRules.BandOf(75, false));
        Assert.Equal(ConditionBand.Worn, ConditionRules.BandOf(74, false));
        Assert.Equal(ConditionBand.Worn, ConditionRules.BandOf(50, false));
        Assert.Equal(ConditionBand.Damaged, ConditionRules.BandOf(49, false));
        Assert.Equal(ConditionBand.Damaged, ConditionRules.BandOf(25, false));
        Assert.Equal(ConditionBand.Failing, ConditionRules.BandOf(24, false));
        Assert.Equal(ConditionBand.Broken, ConditionRules.BandOf(24, true));
        Assert.Equal(ConditionBand.Broken, ConditionRules.BandOf(60, true));

        // failures only from damaged down; breaks from 25 down, likelier the lower; certain at 0
        Assert.Equal((0, 0), (ConditionRules.FailPercent(50), ConditionRules.BreakPercent(26)));
        Assert.Equal(1, ConditionRules.FailPercent(49));
        Assert.Equal(8, ConditionRules.FailPercent(25));
        Assert.Equal(10, ConditionRules.FailPercent(5));
        Assert.Equal(1, ConditionRules.BreakPercent(25));
        Assert.Equal(12, ConditionRules.BreakPercent(14));
        Assert.Equal(100, ConditionRules.BreakPercent(0));
        for (int c = 25; c > 0; c--)
            Assert.True(ConditionRules.BreakPercent(c - 1) > ConditionRules.BreakPercent(c));

        // repair: one band a job, and the lower it starts the longer
        Assert.Equal(100, ConditionRules.RepairTo(60, false));
        Assert.Equal(60, ConditionRules.RepairTo(25, false));
        Assert.Equal(35, ConditionRules.RepairTo(14, false));
        Assert.Equal(35, ConditionRules.RepairTo(14, true));
        Assert.Null(ConditionRules.RepairTo(80, false));
        Assert.True(ConditionRules.RepairTimePercent(60, false) < ConditionRules.RepairTimePercent(30, false));
        Assert.True(ConditionRules.RepairTimePercent(30, false) < ConditionRules.RepairTimePercent(10, false));
        Assert.True(ConditionRules.RepairTimePercent(10, false) < ConditionRules.RepairTimePercent(10, true));
    }

    [Fact]
    public void Wear_GoesByTheAction_TheMaterial_AndWhatItWorksAgainst()
    {
        Assert.Equal(5, ConditionRules.WearTenths(WearAction.Chop, "steel")); // a steel hatchet: two hundred harvests to wear out
        Assert.Equal(100, ConditionRules.WearTenths(WearAction.Impact, "plastic")); // ten points a knock for a plastic case
        Assert.Equal(0, ConditionRules.WearTenths(WearAction.Switch, "plastic")); // a light's batteries run down; it doesn't wear
        int sand = ConditionRules.WearTenths(WearAction.Dig, "steel", ConditionRules.DigAgainstPercent(CoverType.Sand));
        int roots = ConditionRules.WearTenths(WearAction.Dig, "steel", ConditionRules.DigAgainstPercent(CoverType.SparseJungle));
        Assert.Equal((2, 8), (sand, roots));
        Assert.True(ConditionRules.WearTenths(WearAction.Cut, "steel") < ConditionRules.WearTenths(WearAction.Cut, "aluminium"));
        Assert.Equal(WearAction.Chop, ConditionRules.ActionOf(Hatchet));
        Assert.Equal(WearAction.Cut, ConditionRules.ActionOf(OtherwildItems.Knife));
    }

    // ---------- in play ----------

    [Fact]
    public void UsingATool_WearsItALittle_AndAShovelWearsMoreInRootsThanSand()
    {
        var (sim, you, script) = OnAField(CoverType.Sand);
        sim.Cover[new TilePos(10, 11)] = CoverType.SparseJungle;
        Item knife = Give(sim, you, OtherwildItems.Knife);
        Give(sim, you, ReefFish, 1);
        Item shovel = Give(sim, you, PitRules.Shovel);
        Assert.Equal((100, ConditionBand.Good), (knife.Condition, knife.Band));

        script.Then(new ProcessAction(Fillet), new DigPitAction(Direction.East), new DigPitAction(Direction.South));
        sim.RunUntil(Seconds(200));
        Assert.Equal(1000 - 3, knife.ConditionTenths); // a steel knife cutting
        Assert.Equal(1000 - 2 - 8, shovel.ConditionTenths); // sand, then sparse jungle's roots
        Assert.Equal("a knife", knife.Describe());
    }

    [Fact]
    public void DamagedGear_FailsNowAndThen_ButDoesntBreak()
    {
        var (sim, you, script) = OnAField();
        Item flashlight = Give(sim, you, OtherwildItems.Flashlight);
        sim.SetItemCondition(flashlight, 30);
        Assert.Contains("(damaged)", flashlight.Describe());
        int failed = 0;
        sim.GearFailed += (_, _) => failed++;
        for (int k = 0; k < 200; k++)
            script.Then(new ToggleLightAction());
        sim.RunUntil(Seconds(600));
        Assert.InRange(failed, 1, 40); // 6% of the times it's switched on
        Assert.False(flashlight.Broken);
        Assert.Equal(30, flashlight.Condition); // switching it doesn't wear it
    }

    [Fact]
    public void FailingGear_BreaksInTheEnd_AndThenWontWork()
    {
        var (sim, you, script) = OnAField();
        Item flashlight = Give(sim, you, OtherwildItems.Flashlight);
        sim.SetItemCondition(flashlight, 10);
        var broke = new List<Item>();
        var refused = new List<string>();
        sim.GearBroke += (_, item) => broke.Add(item);
        sim.MoveBlocked += (_, why) => refused.Add(why);
        for (int k = 0; k < 200; k++)
            script.Then(new ToggleLightAction());
        sim.RunUntil(Seconds(600));
        Assert.True(flashlight.Broken);
        Assert.Same(flashlight, Assert.Single(broke));
        Assert.Contains("the flashlight breaks", refused);
        Assert.Contains("the flashlight is broken", refused);
        Assert.Contains("(broken)", flashlight.Describe());
    }

    [Fact]
    public void ABrokenTool_IsRefusedByName_AndAnotherWillDo()
    {
        var (sim, you, script) = OnAField();
        Item knife = Give(sim, you, OtherwildItems.Knife);
        Give(sim, you, ReefFish, 1);
        sim.SetItemCondition(knife, 5, broken: true);
        Assert.Equal("your knife is broken", sim.ProcessRefusal(you, Recipe(Fillet)));
        Item spare = Give(sim, you, OtherwildItems.Knife);
        Assert.Null(sim.ProcessRefusal(you, Recipe(Fillet)));
        script.Then(new ProcessAction(Fillet));
        sim.RunUntil(Seconds(120));
        Assert.Equal(1000 - 3, spare.ConditionTenths); // the one that works did the work
        Assert.Equal(50, knife.ConditionTenths);
    }

    // ---------- repair, at the yard's benches ----------

    private static (Simulation Sim, PlayerController Drive, Actor You, IndexedRoom Room) AtTheYards(string roomName)
    {
        IndexedRoom room = Rooms.Value.Rooms.First(r => r.Kind == "yard" && r.Name == roomName);
        var drive = new PlayerController();
        Simulation sim = IslandExpedition.Start(TestContent.NewSession(), TestIslands.World(Island), TestIslands.Chunker(Island),
            new IslandStart((room.X0 + room.X1) / 2.0 + 0.5, (room.Y0 + room.Y1) / 2.0 + 0.5, RunSeed: 9), drive, Features.Value);
        sim.RunUntilInputNeeded();
        Actor you = sim.Actors.Single();
        Assert.Equal(room.Id, sim.RoomAt(you.Position)?.Id);
        return (sim, drive, you, room);
    }

    private static void Do(Simulation sim, PlayerController drive, ActorAction action)
    {
        drive.Pending = action;
        sim.RunUntilInputNeeded();
    }

    [Fact]
    public void ARepair_LiftsTheSameRadioABandAJob_LongerFromLower_UntilItsGood()
    {
        var (sim, drive, you, room) = AtTheYards("Electrical bench");
        string bench = Simulation.RoomStation(room);
        Item radio = Give(sim, you, OtherwildItems.Radio);
        sim.SetItemCondition(radio, 25, ageYears: 10); // the fixture's radio-01
        Assert.Equal("you need a multimeter", sim.JobRefusal(you, Recipe(RadioService), bench, radio.Id));
        Give(sim, you, Meter);
        Give(sim, you, Copper, 3);
        Give(sim, you, FibreTape, 3);
        Assert.Same(radio, Simulation.GearToRepair(you, Recipe(RadioService)));
        var repaired = new List<(Item Item, ConditionBand From)>();
        sim.ItemRepaired += (_, item, from) => repaired.Add((item, from));

        // damaged to worn: half as long again as the recipe's four minutes
        Do(sim, drive, new StartJobAction(RadioService, bench, radio.Id));
        StationJob job = Assert.Single(sim.Jobs);
        Assert.Same(radio, job.Repairing);
        Assert.Equal(Seconds(240) * 150 / 100, job.NeedTicks);
        Assert.Null(you.Inventory.Find(radio.Id));
        Assert.Equal((2, 2), (you.Inventory.Count(Copper), you.Inventory.Count(FibreTape)));
        Do(sim, drive, new WaitAction((int)job.NeedTicks + 500));
        Assert.True(job.Done);
        Assert.Equal((60, ConditionBand.Worn), (radio.Condition, radio.Band));
        Assert.Equal((radio, ConditionBand.Damaged), Assert.Single(repaired));
        Do(sim, drive, new CollectJobAction(bench));
        Assert.Same(radio, you.Inventory.Find(radio.Id)); // the same radio: radio-01 keeps its ID

        // worn to good, at the recipe's own time
        Do(sim, drive, new StartJobAction(RadioService, bench, radio.Id));
        job = Assert.Single(sim.Jobs);
        Assert.Equal(Seconds(240), job.NeedTicks);
        Do(sim, drive, new WaitAction((int)job.NeedTicks + 500));
        Do(sim, drive, new CollectJobAction(bench));
        Assert.Equal((100, ConditionBand.Good), (radio.Condition, radio.Band));
        Assert.Equal(10, radio.AgeYears);

        // good needs nothing; a broken one takes longest, and comes back damaged
        Assert.Equal("the two-way radio is in good condition: it doesn't need repair", sim.JobRefusal(you, Recipe(RadioService), bench, radio.Id));
        Item dead = Give(sim, you, OtherwildItems.Radio);
        sim.SetItemCondition(dead, 12, broken: true);
        Do(sim, drive, new StartJobAction(RadioService, bench, dead.Id));
        job = Assert.Single(sim.Jobs);
        Assert.Equal(Seconds(240) * 250 / 100, job.NeedTicks);
        Do(sim, drive, new WaitAction((int)job.NeedTicks + 500));
        Assert.Equal((35, false, ConditionBand.Damaged), (dead.Condition, dead.Broken, dead.Band));
    }

    [Fact]
    public void AWornHatchet_IsServicedOnTheWorkshopFloor()
    {
        var (sim, drive, you, room) = AtTheYards("Workshop floor");
        string bench = Simulation.RoomStation(room);
        Item hatchet = Give(sim, you, Hatchet);
        sim.SetItemCondition(hatchet, 55);
        Give(sim, you, ToolKit);
        Give(sim, you, Rag, 1);
        Assert.Null(sim.JobRefusal(you, Recipe(ToolService), bench, hatchet.Id));
        Do(sim, drive, new StartJobAction(ToolService, bench, hatchet.Id));
        StationJob job = Assert.Single(sim.Jobs);
        Do(sim, drive, new WaitAction((int)job.NeedTicks + 500));
        Do(sim, drive, new CollectJobAction(bench));
        Assert.Equal(100, hatchet.Condition);
        Assert.Equal(0, you.Inventory.Count(Rag));
        Give(sim, you, Rag, 1);
        Assert.Equal("you have nothing this repairs that needs it", sim.JobRefusal(you, Recipe(ToolService), bench));
        Assert.Equal("that isn't something this repairs", sim.JobRefusal(you, Recipe(ToolService), bench, you.Inventory.All.First(i => i.Kind == ToolKit).Id));
    }

    [Fact]
    public void Condition_BrokenAndAge_AreSaved_AndPlayOnTheSame()
    {
        var (sim, drive, you, _) = AtTheYards("Workshop floor");
        Item light = Give(sim, you, OtherwildItems.Flashlight);
        sim.SetItemCondition(light, 30, ageYears: 7);
        Item knife = Give(sim, you, OtherwildItems.Knife);
        sim.SetItemCondition(knife, 8, broken: true, ageYears: 20);
        Item iron = Give(sim, you, Iron); // new: nothing extra saved

        var drive2 = new PlayerController();
        Simulation back = ExpeditionSnapshot.Restore(TestContent.NewSession(), ExpeditionSnapshot.Read(ExpeditionSnapshot.Save(sim.Session)),
            TestIslands.World(Island), TestIslands.Chunker(Island), drive2, Features.Value);
        Actor them = back.Actors.Single();
        Item light2 = them.Inventory.Find(light.Id)!, knife2 = them.Inventory.Find(knife.Id)!, iron2 = them.Inventory.Find(iron.Id)!;
        Assert.Equal((300, false, 7), (light2.ConditionTenths, light2.Broken, light2.AgeYears));
        Assert.Equal((80, true, 20), (knife2.ConditionTenths, knife2.Broken, knife2.AgeYears));
        Assert.Equal((1000, false, 0), (iron2.ConditionTenths, iron2.Broken, iron2.AgeYears));
        Assert.Equal(sim.ComputeStateHash(), back.ComputeStateHash());
        Assert.Equal(ExpeditionSnapshot.ToJson(sim.Session), ExpeditionSnapshot.ToJson(back.Session));

        // the same rolls on both sides: switching the damaged light on and off alike
        for (int k = 0; k < 6; k++)
        {
            Do(sim, drive, new ToggleLightAction());
            Do(back, drive2, new ToggleLightAction());
        }
        Assert.Equal(sim.ComputeStateHash(), back.ComputeStateHash());
    }

    // ---------- found gear ----------

    [Fact]
    public void FoundGear_IsAgedByWhereItLies_EachKindAtItsOwnRate_AndTheYardsRadioIsDamaged()
    {
        IslandWorld world = TestIslands.World(Island);
        Site yard = world.Works.Sites.First(s => s.Kind == "yard");
        var found = ItemPlan.Build(world, 3, TestContent.Catalog).All
            .Select(l => (l.X, l.Y, Items: l.Item.SelfAndNested().ToList()))
            .ToList();
        var gear = found.SelectMany(f => f.Items).Where(i => i.HasCondition).ToList();
        Assert.NotEmpty(gear);
        Assert.All(gear, i => Assert.InRange(i.AgeYears, 0, 30));
        Assert.Contains(gear, i => i.AgeYears > 0 && i.Condition < 100);

        // radio-01: on the yard's electrical bench, ten years old and damaged at 25, not broken
        Item radio01 = found.Where(f => Math.Sqrt((f.X - yard.X) * (f.X - yard.X) + (f.Y - yard.Y) * (f.Y - yard.Y)) <= yard.R)
            .SelectMany(f => f.Items).Single(i => i.Kind == OtherwildItems.Radio && i.AgeYears == 10 && i.ConditionTenths == 250);
        Assert.False(radio01.Broken);

        // a digital radio ages faster than a steel blade lying as long
        var radios = gear.Where(i => i.Kind == OtherwildItems.Radio && i != radio01).ToList();
        var blades = gear.Where(i => i.Kind == OtherwildItems.Knife || i.Kind == Hatchet || i.Kind == OtherwildItems.Machete).ToList();
        Assert.NotEmpty(radios);
        Assert.NotEmpty(blades);
        Assert.True(radios.Average(i => i.Condition) < blades.Average(i => i.Condition),
            $"radios average {radios.Average(i => i.Condition):0}, blades {blades.Average(i => i.Condition):0}");
        // and anything this worn may be broken already, nothing better is
        Assert.All(gear.Where(i => i.Broken), i => Assert.True(i.Condition <= ConditionRules.BreaksFrom, $"{i} is broken at {i.Condition}"));
    }
}
