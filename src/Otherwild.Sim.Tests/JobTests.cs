using Otherwild.Content;
using Otherwild.Sim.Actors;
using Otherwild.Sim.ContentIntegration;
using Otherwild.Sim.Snapshots;
using Otherwild.Sim.World;
using Otherwild.Sim.World.Generation;
using Xunit;

namespace Otherwild.Sim.Tests;

/// <summary>
/// P5b-2: timed jobs at stations. Cooking and boiling over a burning fire pit, salvage and tape at the coastal service
/// yard's benches. Starting takes the inputs (and any safe water) and leaves the tools with the job; it works on the
/// world clock (a pit job only while the fire burns); done, what it made waits at the station until collected;
/// cancelled, everything comes back. Start, completion and cancelling settle once, and a job is saved half done.
/// Also: sparse jungle takes a pit with a machete or a shovel, and driftwood lies above high water.
/// </summary>
public class JobTests
{
    private static readonly ContentId Boil = new("otherwild:boil-water");
    private static readonly ContentId CookFish = new("otherwild:cook-reef-fish");
    private static readonly ContentId CookGreens = new("otherwild:cook-wild-greens");
    private static readonly ContentId FishMeal = new("otherwild:make-coconut-fish-meal");
    private static readonly ContentId Salvage = new("otherwild:extract-circuit-components");
    private static readonly ContentId Tape = new("otherwild:conductive-fibre-tape");
    private static readonly ContentId SplitCoconut = new("otherwild:split-coconut");

    private static readonly ContentId Pot = new("otherwild:cooking-pot");
    private static readonly ContentId Iron = new("otherwild:soldering-iron");
    private static readonly ContentId Driftwood = new("otherwild:driftwood");
    private static readonly ContentId Tinder = new("otherwild:dry-tinder");
    private static readonly ContentId Fillet = new("otherwild:raw-fish-fillet");
    private static readonly ContentId CookedFish = new("otherwild:cooked-reef-fish");
    private static readonly ContentId Greens = new("otherwild:wild-greens");
    private static readonly ContentId CookedGreens = new("otherwild:cooked-greens");
    private static readonly ContentId Flesh = new("otherwild:coconut-flesh");
    private static readonly ContentId Meal = new("otherwild:coconut-fish-meal");
    private static readonly ContentId Copper = new("otherwild:copper-wire");
    private static readonly ContentId Plastic = new("otherwild:plastic-sheeting");
    private static readonly ContentId Epoxy = new("otherwild:epoxy-pack");
    private static readonly ContentId Ring = new("otherwild:insulator-ring");
    private static readonly ContentId FibreTape = new("otherwild:conductive-tape");

    private const string Island = "Default";

    private static readonly Lazy<FeatureIndex> Features = new(() => FeatureIndex.Build(TestIslands.World(Island)));
    private static readonly Lazy<RoomIndex> Rooms = new(() => RoomIndex.Build(TestIslands.World(Island)));

    private static readonly Loadout WithPack = new("tester", Skills.None, new[] { (OtherwildItems.Daypack, 1) });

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

    private static long Seconds(int s) => s * 100L;

    private static RecipeDefinition Recipe(ContentId id) => TestContent.Registry.Get<RecipeDefinition>(id.Value);

    private static Item Give(Simulation sim, Actor actor, ContentId kind, int? amount = null)
    {
        Item item = sim.CreateItem(kind, amount);
        Assert.True(sim.GiveItem(actor, item), $"couldn't give {kind}");
        return item;
    }

    private static List<string> Refusals(Simulation sim)
    {
        var reasons = new List<string>();
        sim.MoveBlocked += (_, why) => reasons.Add(why);
        return reasons;
    }

    /// <summary>A grass field with a freshwater pool to the west of you at (10, 10).</summary>
    private static WorldMap Field(CoverType cover = CoverType.Grass)
    {
        var map = new WorldMap(40, 40);
        for (int y = 0; y < 40; y++)
            for (int x = 0; x < 40; x++)
                map.Cover[new TilePos(x, y)] = cover;
        map.Cover[new TilePos(9, 10)] = CoverType.ShallowWater;
        return map;
    }

    /// <summary>You at (10, 10) with a daypack and a pit dug to the east, at (11, 10); lit if <paramref name="lit"/> (tinder and three logs).</summary>
    private static (Simulation Sim, Actor You, Script Do, TilePos Pit, string Station) AtAPit(bool lit = true)
    {
        var sim = new Simulation(TestContent.NewSession(), Field(), seed: 7);
        var script = new Script(new DigPitAction(Direction.East));
        Actor you = sim.AddActor("You", '@', new TilePos(10, 10), Species.Human, script, loadout: WithPack);
        sim.RunUntil(Seconds(70));
        var pit = new TilePos(11, 10);
        string station = Simulation.PitStation(Assert.IsType<FirePit>(sim.PitAt(pit)));
        if (lit)
        {
            Item wood = Give(sim, you, Driftwood, 3);
            Item tinder = Give(sim, you, Tinder, 1);
            Give(sim, you, OtherwildItems.Lighter);
            script.Then(new FeedPitAction(tinder.Id, Direction.East), new FeedPitAction(wood.Id, Direction.East),
                new FeedPitAction(wood.Id, Direction.East), new FeedPitAction(wood.Id, Direction.East),
                new IgniteAction(Direction.East, OtherwildItems.Lighter));
            sim.RunUntil(Seconds(100));
            Assert.NotNull(sim.FireAt(pit));
        }
        return (sim, you, script, pit, station);
    }

    // ---------- at a fire pit ----------

    [Fact]
    public void CookingAFillet_TakesItsTimeOverThePitsFire_ThenWaitsThere_UntilCollected()
    {
        var (sim, you, script, _, station) = AtAPit();
        Item pot = Give(sim, you, Pot);
        Give(sim, you, Fillet, 2);
        Assert.Contains(sim.StationsWithinReach(you), s => s.Key == station && s.Kind == StationRules.Cook);
        Assert.Null(sim.JobRefusal(you, Recipe(CookFish), station));
        var started = new List<StationJob>();
        var completed = new List<StationJob>();
        var collected = new List<IReadOnlyList<GatheredYield>>();
        sim.JobStarted += (_, j) => started.Add(j);
        sim.JobCompleted += j => completed.Add(j);
        sim.JobCollected += (_, _, made, _) => collected.Add(made);

        script.Then(new StartJobAction(CookFish, station));
        sim.RunUntil(sim.CurrentTick + Seconds(10));
        StationJob job = Assert.Single(sim.Jobs);
        Assert.Same(job, Assert.Single(started));
        Assert.Same(job, sim.JobAt(station));
        Assert.Equal($"jobs:{station}:{job.StartTick}", job.Id);
        Assert.Equal(1, you.Inventory.Count(Fillet)); // one used up
        Assert.Equal(0, you.Inventory.Count(Pot)); // the pot is on the fire
        Assert.Same(pot, Assert.Single(job.ToolsHeld));
        Assert.Equal(Seconds(120), job.NeedTicks);
        Assert.True(sim.Session.IsProcessed(job.Id + "/started"));

        sim.RunUntil(job.StartTick + job.NeedTicks - Seconds(10));
        Assert.False(job.Done);
        Assert.InRange(job.Percent, 80, 99);
        sim.RunUntil(job.StartTick + job.NeedTicks + Seconds(5));
        Assert.True(job.Done);
        Assert.Same(job, Assert.Single(completed));
        Assert.True(sim.Session.IsProcessed(job.Id + "/completed"));
        Assert.Equal(CookedFish, Assert.Single(job.Output).Kind);
        Assert.Equal(0, you.Inventory.Count(CookedFish)); // it waits at the pit

        script.Then(new CollectJobAction(station));
        sim.RunUntil(sim.CurrentTick + Seconds(10));
        Assert.Empty(sim.Jobs);
        Assert.Equal(1, you.Inventory.Count(CookedFish));
        Assert.Same(pot, you.Inventory.Find(pot.Id)); // the same pot back
        Assert.Equal(new[] { new GatheredYield(CookedFish, 1) }, Assert.Single(collected));
    }

    [Fact]
    public void APitJob_NeedsTheFireLit_AndStopsWhileItsOut()
    {
        var (sim, you, script, pit, station) = AtAPit(lit: false);
        Give(sim, you, Pot);
        Give(sim, you, Fillet, 1);
        Assert.Equal("the fire isn't lit", sim.JobRefusal(you, Recipe(CookFish), station));

        Item tinder = Give(sim, you, Tinder, 1);
        Item wood = Give(sim, you, Driftwood, 1);
        Give(sim, you, OtherwildItems.Lighter);
        Give(sim, you, OtherwildItems.FireExtinguisher);
        script.Then(new FeedPitAction(tinder.Id, Direction.East), new FeedPitAction(wood.Id, Direction.East),
            new IgniteAction(Direction.East, OtherwildItems.Lighter), new StartJobAction(CookFish, station));
        sim.RunUntil(sim.CurrentTick + Seconds(30));
        StationJob job = Assert.Single(sim.Jobs);
        sim.RunUntil(job.StartTick + Seconds(40));
        Assert.True(job.DoneTicks >= Seconds(36), $"only {job.DoneTicks} ticks over the fire");

        script.Then(new ExtinguishAction(Direction.East));
        sim.RunUntil(sim.CurrentTick + Seconds(10));
        Assert.Null(sim.FireAt(pit));
        long cooked = job.DoneTicks;
        sim.RunUntil(sim.CurrentTick + Seconds(120));
        Assert.Equal(cooked, job.DoneTicks); // a pot over a cold pit doesn't cook
        Assert.False(job.Done);
    }

    [Fact]
    public void Boiling_MakesTheSameCanteensWaterSafe()
    {
        var (sim, you, script, _, station) = AtAPit();
        Give(sim, you, Pot);
        Item canteen = Give(sim, you, OtherwildItems.Canteen); // full of clean water from the store
        Assert.Equal("you have no untreated water to boil", sim.JobRefusal(you, Recipe(Boil), station));

        script.Then(new FillAction(canteen.Id, Direction.West));
        sim.RunUntil(sim.CurrentTick + Seconds(20));
        Assert.True(canteen.Unsafe);
        Assert.Same(canteen, Simulation.WaterToBoil(you));
        Assert.Null(sim.JobRefusal(you, Recipe(Boil), station, canteen.Id));

        script.Then(new StartJobAction(Boil, station, canteen.Id));
        sim.RunUntil(sim.CurrentTick + Seconds(10));
        StationJob job = Assert.Single(sim.Jobs);
        Assert.Same(canteen, job.Boiling);
        Assert.Null(you.Inventory.Find(canteen.Id)); // on the fire

        sim.RunUntil(job.StartTick + job.NeedTicks + Seconds(5));
        Assert.True(job.Done);
        Assert.False(canteen.Unsafe);
        Assert.Empty(job.Output);

        script.Then(new CollectJobAction(station));
        sim.RunUntil(sim.CurrentTick + Seconds(10));
        Assert.Same(canteen, you.Inventory.Find(canteen.Id));
        Assert.Equal(1500, canteen.Amount);
        Assert.False(canteen.Unsafe);
    }

    [Fact]
    public void CookingGreens_TakesUntreatedWaterFirst_ForItBoilsInThePot()
    {
        // step 2.3: a recipe over heat takes any water (water: any by default), untreated first; before, only safe water
        var (sim, you, script, _, station) = AtAPit();
        Give(sim, you, Pot);
        Give(sim, you, Greens, 2);
        Assert.Equal(RecipeDefinition.AnyWater, Recipe(CookGreens).Water);
        Assert.Equal("you need 250 ml of water", sim.JobRefusal(you, Recipe(CookGreens), station));

        Item bottle = Give(sim, you, OtherwildItems.WaterBottle); // clean, from the store
        Item canteen = Give(sim, you, OtherwildItems.Canteen);
        script.Then(new FillAction(canteen.Id, Direction.West)); // full, untreated
        sim.RunUntil(sim.CurrentTick + Seconds(20));
        Assert.True(canteen.Unsafe);
        int full = bottle.Amount;
        Assert.Equal(full + 1500, sim.WaterCarriedFor(you, Recipe(CookGreens)));
        Assert.Null(sim.JobRefusal(you, Recipe(CookGreens), station));

        script.Then(new StartJobAction(CookGreens, station));
        sim.RunUntil(sim.CurrentTick + Seconds(10));
        StationJob job = Assert.Single(sim.Jobs);
        Assert.Equal((250, 250), (job.WaterMl, job.UntreatedWaterMl));
        Assert.Equal(1250, canteen.Amount);
        Assert.Equal(full, bottle.Amount); // the safe water isn't touched

        sim.RunUntil(job.StartTick + job.NeedTicks + Seconds(5));
        Assert.True(job.Done);
        Assert.Equal(2, job.Output.Sum(i => i.Amount));
        Assert.All(job.Output, i => Assert.Equal(CookedGreens, i.Kind));
    }

    [Fact]
    public void CancellingAJob_GivesBackItsInputsToolsAndWater_Once()
    {
        var (sim, you, script, _, station) = AtAPit();
        Item pot = Give(sim, you, Pot);
        Give(sim, you, Fillet, 1);
        Give(sim, you, Flesh, 1);
        Item bottle = Give(sim, you, OtherwildItems.WaterBottle);
        int full = bottle.Amount;
        var cancelled = new List<StationJob>();
        sim.JobCancelled += (_, j, _) => cancelled.Add(j);
        List<string> refused = Refusals(sim);

        script.Then(new StartJobAction(FishMeal, station));
        sim.RunUntil(sim.CurrentTick + Seconds(10));
        StationJob job = Assert.Single(sim.Jobs);
        Assert.Equal((0, 0, 0, full - 250), (you.Inventory.Count(Fillet), you.Inventory.Count(Flesh), you.Inventory.Count(Pot), bottle.Amount));

        script.Then(new CollectJobAction(station)); // not done yet
        sim.RunUntil(sim.CurrentTick + Seconds(10));
        Assert.Contains("Make Coconut Fish Meal isn't done yet", refused);

        script.Then(new CancelJobAction(station), new CancelJobAction(station));
        sim.RunUntil(sim.CurrentTick + Seconds(20));
        Assert.Empty(sim.Jobs);
        Assert.Same(job, Assert.Single(cancelled));
        Assert.True(sim.Session.IsProcessed(job.Id + "/cancelled"));
        Assert.False(sim.Session.IsProcessed(job.Id + "/completed"));
        Assert.Contains("there's nothing being worked there", refused); // the second cancel
        Assert.Equal((1, 1, full), (you.Inventory.Count(Fillet), you.Inventory.Count(Flesh), bottle.Amount));
        Assert.Same(pot, you.Inventory.Find(pot.Id));

        sim.RunUntil(sim.CurrentTick + Seconds(400));
        Assert.Equal(0, you.Inventory.Count(Meal)); // nothing was made
    }

    [Fact]
    public void AStation_WorksOneJobAtATime_AndOnlyItsOwnRecipes()
    {
        var (sim, you, script, _, station) = AtAPit();
        Give(sim, you, Pot);
        Give(sim, you, Fillet, 2);
        Give(sim, you, Iron);
        Give(sim, you, OtherwildItems.CircuitBoard, 1);
        Give(sim, you, OtherwildItems.Coconut, 1);
        Give(sim, you, OtherwildItems.Knife);
        Assert.Equal("that isn't worked at the fire pit", sim.JobRefusal(you, Recipe(Salvage), station));
        Assert.Equal("that's worked in your hands, not at a station", sim.JobRefusal(you, Recipe(SplitCoconut), station));
        Assert.Equal("you can't reach that from here", sim.JobRefusal(you, Recipe(CookFish), "pit:0:0"));

        script.Then(new StartJobAction(CookFish, station));
        sim.RunUntil(sim.CurrentTick + Seconds(10));
        Give(sim, you, Pot); // a second pot doesn't make it a second fire
        Assert.Equal("the fire pit is in use (Cook Reef Fish)", sim.JobRefusal(you, Recipe(CookFish), station));
        StationJob job = Assert.Single(sim.Jobs);
        sim.RunUntil(job.StartTick + job.NeedTicks + Seconds(5));
        Assert.Equal("Cook Reef Fish is waiting at the fire pit: take it first", sim.JobRefusal(you, Recipe(CookFish), station));
        Assert.Equal(new[] { Boil, CookFish, CookGreens, FishMeal }, sim.RecipesAt(StationRules.Cook).Select(r => r.Id));
    }

    // ---------- digging ----------

    [Fact]
    public void SparseJungle_TakesAPit_OnceAMacheteOrAShovelClearsIt_AndAShovelDigsFaster()
    {
        var sim = new Simulation(TestContent.NewSession(), Field(CoverType.SparseJungle), seed: 7);
        sim.Cover[new TilePos(10, 11)] = CoverType.DenseJungle;
        sim.Cover[new TilePos(10, 9)] = CoverType.Grass;
        var script = new Script();
        Actor you = sim.AddActor("You", '@', new TilePos(10, 10), Species.Human, script, loadout: WithPack);
        TilePos east = new(11, 10), south = new(10, 11), north = new(10, 9);
        Assert.Equal("you need a machete or a shovel to clear the sparse jungle", sim.DigRefusal(you, east));
        Assert.Equal("you can't dig a pit in dense jungle", sim.DigRefusal(you, south));

        Give(sim, you, OtherwildItems.Machete);
        Assert.Null(sim.DigRefusal(you, east));
        Assert.Equal("you can't dig a pit in dense jungle", sim.DigRefusal(you, south)); // never
        Assert.Equal(PitRules.DigTicks + PitRules.ClearTicks, sim.DigTicks(you, east));
        Assert.Equal(PitRules.DigTicks, sim.DigTicks(you, north));

        Give(sim, you, PitRules.Shovel);
        Assert.Equal(PitRules.DigTicks / 2 + PitRules.ClearTicks, sim.DigTicks(you, east));
        Assert.Equal(PitRules.DigTicks / 2, sim.DigTicks(you, north));

        // a pit is there as the digging starts; the next one waits until it's dug
        script.Then(new DigPitAction(Direction.East), new DigPitAction(Direction.North));
        sim.RunUntil(Seconds(50)); // 30 s to clear the jungle and 30 s to dig it, with the shovel
        Assert.NotNull(sim.PitAt(east));
        Assert.Null(sim.PitAt(north));
        sim.RunUntil(Seconds(65));
        Assert.NotNull(sim.PitAt(north));
        Assert.Equal(Seconds(90), you.NextActTick); // 30 s for the grass
        Assert.Equal(CoverType.SparseJungle, sim.Cover[east]); // the ground is the same: the pit holds the fire
    }

    // ---------- at the coastal service yard's benches ----------

    /// <summary>An expedition landed in one of the coastal service yard's rooms.</summary>
    private static (Simulation Sim, PlayerController Drive, Actor You, IndexedRoom Room) AtTheYards(string roomName)
    {
        IndexedRoom room = Rooms.Value.Rooms.First(r => r.Kind == "yard" && r.Name == roomName);
        var drive = new PlayerController();
        Simulation sim = IslandExpedition.Start(TestContent.NewSession(), TestIslands.World(Island), TestIslands.Chunker(Island),
            new IslandStart((room.X0 + room.X1) / 2.0 + 0.5, (room.Y0 + room.Y1) / 2.0 + 0.5, RunSeed: 9), drive, Features.Value);
        sim.RunUntilInputNeeded();
        Actor you = sim.Actors.Single();
        Assert.Equal(room.Title, sim.RoomAt(you.Position)?.Title); // landed in the room
        Assert.Equal(room.Id, sim.RoomAt(you.Position)?.Id);
        return (sim, drive, you, room);
    }

    private static void Do(Simulation sim, PlayerController drive, ActorAction action)
    {
        drive.Pending = action;
        sim.RunUntilInputNeeded();
    }

    [Fact]
    public void TheWorkshopFloor_TakesApartACircuitBoard_ForWireAndAnInsulatorRing()
    {
        var (sim, drive, you, room) = AtTheYards("Workshop floor");
        string station = Simulation.RoomStation(room);
        StationPlace bench = Assert.Single(sim.StationsWithinReach(you), s => s.Key == station);
        Assert.Equal(StationRules.Salvage, bench.Kind);
        Assert.Equal("the workshop floor", bench.Name);
        Assert.Equal("you need a soldering iron", sim.JobRefusal(you, Recipe(Salvage), station));
        Item iron = Give(sim, you, Iron);
        Give(sim, you, OtherwildItems.CircuitBoard, 1);
        int copper = you.Inventory.Count(Copper), rings = you.Inventory.Count(Ring);

        Do(sim, drive, new StartJobAction(Salvage, station));
        StationJob job = Assert.Single(sim.Jobs);
        Assert.Equal(0, you.Inventory.Count(OtherwildItems.CircuitBoard));
        Do(sim, drive, new WaitAction((int)job.NeedTicks + 500));
        Assert.True(job.Done);
        Do(sim, drive, new CollectJobAction(station));
        Assert.Equal((copper + 1, rings + 1), (you.Inventory.Count(Copper), you.Inventory.Count(Ring)));
        Assert.Same(iron, you.Inventory.Find(iron.Id));
    }

    [Fact]
    public void TheElectricalBench_MakesTape_AndAJobIsSavedHalfDone_AndDone_AndPlaysOnTheSame()
    {
        var (sim, drive, you, room) = AtTheYards("Electrical bench");
        string station = Simulation.RoomStation(room);
        Assert.Equal(StationRules.Repair, Assert.Single(sim.StationsWithinReach(you), s => s.Key == station).Kind);
        Assert.Equal("that isn't worked at the electrical bench", sim.JobRefusal(you, Recipe(Salvage), station));
        Item iron = Give(sim, you, Iron);
        Give(sim, you, Copper, 1);
        Give(sim, you, Plastic, 1);
        Give(sim, you, Epoxy, 1);
        Assert.Null(sim.JobRefusal(you, Recipe(Tape), station));

        Do(sim, drive, new StartJobAction(Tape, station));
        StationJob job = Assert.Single(sim.Jobs);
        Do(sim, drive, new WaitAction((int)(job.NeedTicks / 2)));
        Assert.InRange(job.Percent, 40, 60);

        // saved half done: put back, it's the same, and both play on alike
        var drive2 = new PlayerController();
        Simulation back = Restore(sim, drive2);
        StationJob again = Assert.Single(back.Jobs);
        Assert.Equal((job.Id, job.Recipe.Id, job.DoneTicks, job.NeedTicks, job.Done), (again.Id, again.Recipe.Id, again.DoneTicks, again.NeedTicks, again.Done));
        Assert.Equal(iron.Id, Assert.Single(again.ToolsHeld).Id);
        Assert.Equal(sim.ComputeStateHash(), back.ComputeStateHash());
        Assert.Equal(ExpeditionSnapshot.ToJson(sim.Session), ExpeditionSnapshot.ToJson(back.Session));

        int rest = (int)(job.NeedTicks / 2) + 1000;
        Do(sim, drive, new WaitAction(rest));
        Do(back, drive2, new WaitAction(rest));
        Assert.True(job.Done);
        Assert.True(again.Done);
        Assert.Equal(sim.ComputeStateHash(), back.ComputeStateHash());

        // saved done, with the tape waiting at the bench
        var drive3 = new PlayerController();
        Simulation done = Restore(back, drive3);
        StationJob waiting = Assert.Single(done.Jobs);
        Assert.True(waiting.Done);
        Assert.Equal(2, waiting.Output.Sum(i => i.Amount));
        Assert.Equal(ExpeditionSnapshot.ToJson(back.Session), ExpeditionSnapshot.ToJson(done.Session));
        Actor them = done.Actors.Single();
        Do(done, drive3, new CollectJobAction(station));
        Assert.Equal(2, them.Inventory.Count(FibreTape));
        Assert.NotNull(them.Inventory.Find(iron.Id));
        Assert.Empty(done.Jobs);
    }

    private static Simulation Restore(Simulation sim, PlayerController drive)
    {
        byte[] saved = ExpeditionSnapshot.Save(sim.Session);
        Simulation back = ExpeditionSnapshot.Restore(TestContent.NewSession(), ExpeditionSnapshot.Read(saved), TestIslands.World(Island),
            TestIslands.Chunker(Island), drive, Features.Value);
        return back;
    }

    // ---------- the island ----------

    [Fact]
    public void Driftwood_LiesAboveHighWater_WhereItsBeachHasGroundTheTideNeverCovers()
    {
        // A26: the spot was the beach tile nearest the water, awash at high tide
        IslandWorld world = TestIslands.World(Island);
        var planned = SourcePlan.Build(world, TestContent.Registry).All.Where(s => s.Kind.Id.Local == "beach-driftwood-line").Take(3).ToList();
        Assert.NotEmpty(planned);
        int aboveTide = 0;
        foreach (SourceInstance source in planned)
        {
            Simulation sim = IslandExpedition.Start(TestContent.NewSession(), world, TestIslands.Chunker(Island),
                new IslandStart(source.AnchorX, source.AnchorY, RunSeed: 5), new PlayerController(), Features.Value);
            IslandWindow window = sim.Session.Island!;
            TilePos? found = sim.SpotOf(sim.Sources!.Find(source.Id)!);
            Assert.True(found.HasValue, $"{source} has no spot");
            TilePos spot = found!.Value;
            Assert.Equal(World.Generation.Cover.Beach, window.GroundAt(spot));
            if (sim.Map.Water[spot].Kind != WaterKind.Sea)
            {
                aboveTide++;
                continue;
            }
            // awash at high water only if its chunk's beach has no ground above it
            var (ix, iy) = sim.ToIsland(spot);
            long cx = ix / IslandChunker.ChunkSize * IslandChunker.ChunkSize, cy = iy / IslandChunker.ChunkSize * IslandChunker.ChunkSize;
            TilePos corner = sim.FromIsland(cx, cy);
            for (int y = 0; y < IslandChunker.ChunkSize; y++)
            {
                for (int x = 0; x < IslandChunker.ChunkSize; x++)
                {
                    var t = new TilePos(corner.X + x, corner.Y + y);
                    Assert.False(window.GroundAt(t) == World.Generation.Cover.Beach && sim.Map.Water[t].Kind != WaterKind.Sea,
                        $"{source}'s spot {spot} is under the tide, but its chunk's beach is dry at {t}");
                }
            }
        }
        Assert.True(aboveTide > 0, "no driftwood lies above high water");
    }

    [Fact]
    public void TheYard_UsuallyHasACookingPotASolderingIronAndEpoxy()
    {
        IslandWorld world = TestIslands.World(Island);
        Site yard = world.Works.Sites.First(s => s.Kind == "yard");
        int pots = 0, irons = 0, epoxy = 0;
        for (ulong runSeed = 1; runSeed <= 6; runSeed++)
        {
            var there = ItemPlan.Build(world, runSeed, TestContent.Catalog).All
                .Where(l => Math.Sqrt((l.X - yard.X) * (l.X - yard.X) + (l.Y - yard.Y) * (l.Y - yard.Y)) <= yard.R)
                .SelectMany(l => l.Item.SelfAndNested())
                .ToList();
            pots += there.Any(i => i.Kind == Pot) ? 1 : 0;
            irons += there.Any(i => i.Kind == Iron) ? 1 : 0;
            epoxy += there.Any(i => i.Kind == Epoxy) ? 1 : 0;
        }
        Assert.True(pots >= 2 && irons >= 2 && epoxy >= 2, $"in six runs the yard had a pot {pots} times, a soldering iron {irons}, epoxy {epoxy}");
    }
}
