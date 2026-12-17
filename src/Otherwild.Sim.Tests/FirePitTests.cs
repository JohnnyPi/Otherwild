using Otherwild.Content;
using Otherwild.Sim.Actors;
using Otherwild.Sim.ContentIntegration;
using Otherwild.Sim.Snapshots;
using Otherwild.Sim.World;
using Otherwild.Sim.World.Generation;
using Xunit;

namespace Otherwild.Sim.Tests;

/// <summary>
/// P5b: fire pits. Dug in earth or sand beside you, fed wood and tinder, lit like anything else. The fire in a pit
/// is an ordinary fire, but the pit holds it: it burns only its wood, passes no heat to the ground around, burns
/// down as the wood goes, lights a torch held to it, and a torch lit from it sets grass alight as any torch does.
/// </summary>
public class FirePitTests
{
    private static readonly ContentId Driftwood = new("otherwild:driftwood");
    private static readonly ContentId Tinder = new("otherwild:dry-tinder");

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

    private static WorldMap Field(CoverType cover, int size = 40)
    {
        var map = new WorldMap(size, size);
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                map.Cover[new TilePos(x, y)] = cover;
        return map;
    }

    private static long Seconds(int s) => s * 100L;

    /// <summary>A field with someone at (10, 10) who has dug a pit to the east, at (11, 10).</summary>
    private static (Simulation Sim, Actor You, Script Do, TilePos Pit) WithPit(CoverType cover = CoverType.Grass)
    {
        var sim = new Simulation(TestContent.NewSession(), Field(cover), seed: 7);
        var script = new Script(new DigPitAction(Direction.East));
        Actor you = sim.AddActor("You", '@', new TilePos(10, 10), Species.Human, script, loadout: Loadout.ParkStaff);
        sim.RunUntil(Seconds(70));
        var pit = new TilePos(11, 10);
        Assert.NotNull(sim.PitAt(pit));
        return (sim, you, script, pit);
    }

    private static Item Give(Simulation sim, Actor actor, ContentId kind, int? amount = null)
    {
        Item item = sim.CreateItem(kind, amount);
        Assert.True(sim.GiveItem(actor, item), $"couldn't give {kind}");
        return item;
    }

    // ---------- digging ----------

    [Fact]
    public void DiggingAPit_BesideYou_MakesOne_AndTakesAMinute()
    {
        var sim = new Simulation(TestContent.NewSession(), Field(CoverType.Sand), seed: 7);
        var dug = new List<FirePit>();
        sim.FirePitDug += (_, pit) => dug.Add(pit);
        sim.AddActor("You", '@', new TilePos(10, 10), Species.Human,
            new Script(new DigPitAction(Direction.South), new DigPitAction(Direction.West)), loadout: Loadout.ParkStaff);
        sim.RunUntil(Seconds(50));
        FirePit pit = Assert.Single(sim.Pits); // the second waits until the first is dug
        Assert.Same(pit, Assert.Single(dug));
        Assert.Same(pit, sim.PitAt(new TilePos(10, 11)));
        Assert.Equal(new TilePos(10, 11), sim.TileOf(pit));
        Assert.Equal(0, pit.Fuel);
        Assert.Equal(CoverType.Sand, sim.Cover[new TilePos(10, 11)]); // the ground isn't changed: the pit is
        sim.RunUntil(Seconds(70));
        Assert.Equal(2, sim.Pits.Count());
        Assert.NotNull(sim.PitAt(new TilePos(9, 10)));
    }

    [Fact]
    public void APit_IsntDugInWaterOrRock_OutOfReach_OrTwice()
    {
        var (sim, you, script, pit) = WithPit();
        sim.Cover[new TilePos(9, 10)] = CoverType.ShallowWater;
        sim.Cover[new TilePos(10, 9)] = CoverType.BareRock;
        Assert.Equal("you can't dig a pit in shallow water", sim.DigRefusal(you, new TilePos(9, 10)));
        Assert.Equal("you can't dig a pit in bare rock", sim.DigRefusal(you, new TilePos(10, 9)));
        Assert.Equal("there's a fire pit there already", sim.DigRefusal(you, pit));
        Assert.Equal("you can't dig there from here", sim.DigRefusal(you, new TilePos(13, 10)));
        Assert.Null(sim.DigRefusal(you, new TilePos(10, 11)));

        script.Then(new DigPitAction(Direction.West));
        sim.RunUntil(Seconds(140));
        Assert.Single(sim.Pits); // refused: nothing dug
    }

    // ---------- feeding and lighting ----------

    [Fact]
    public void Wood_GoesInAPit_UpToWhatItHolds_AndOtherThingsDont()
    {
        var (sim, you, script, pit) = WithPit();
        Item wood = Give(sim, you, Driftwood, 4);
        Item flashlight = Give(sim, you, OtherwildItems.Flashlight);
        Assert.Equal("the flashlight won't do in a fire", sim.FeedRefusal(you, flashlight, pit));
        script.Then(new FeedPitAction(wood.Id, Direction.East));
        sim.RunUntil(Seconds(80));
        FirePit fire = sim.PitAt(pit)!;
        Assert.Equal(300, fire.Fuel);
        Assert.Equal(3, you.Inventory.Count(Driftwood));

        script.Then(new FeedPitAction(wood.Id, Direction.East), new FeedPitAction(wood.Id, Direction.East));
        sim.RunUntil(Seconds(90));
        Assert.Equal(PitRules.MaxFuel, fire.Fuel);
        Assert.Equal("the pit is full", sim.FeedRefusal(you, wood, pit));
        script.Then(new FeedPitAction(wood.Id, Direction.East));
        sim.RunUntil(Seconds(100));
        Assert.Equal(1, you.Inventory.Count(Driftwood)); // the refused piece stays in hand
    }

    [Fact]
    public void AMatchOrALighter_WontLightBareWood_ButTinderUnderItCatches()
    {
        var (sim, you, script, pit) = WithPit();
        Item wood = Give(sim, you, Driftwood, 1);
        Item tinder = Give(sim, you, Tinder, 1);
        Give(sim, you, OtherwildItems.Lighter);
        var caught = new List<bool>();
        sim.Kindled += (_, _, c) => caught.Add(c);

        script.Then(new FeedPitAction(wood.Id, Direction.East), new IgniteAction(Direction.East, OtherwildItems.Lighter));
        sim.RunUntil(Seconds(90));
        Assert.Equal(new[] { false }, caught); // 40 + 30: never enough
        Assert.Null(sim.FireAt(pit));
        Assert.Equal(PitRules.WoodBurnable, sim.BurnableAt(pit));

        script.Then(new FeedPitAction(tinder.Id, Direction.East), new IgniteAction(Direction.East, OtherwildItems.Lighter));
        sim.RunUntil(Seconds(110));
        Assert.Equal(new[] { false, true }, caught); // 40 + 100: it takes
        Fire fire = Assert.IsType<Fire>(sim.FireAt(pit));
        Assert.True(fire.FuelSteps > 250, $"only {fire.FuelSteps} steps of wood burning");
        Assert.Equal(0, sim.PitAt(pit)!.Fuel); // the fire holds the wood now
    }

    /// <summary>A field with a pit to the east of you burning a tinder and a piece of driftwood, lit with a lighter.</summary>
    private static (Simulation Sim, Actor You, Script Do, TilePos Pit) Burning(CoverType cover = CoverType.Grass)
    {
        var (sim, you, script, pit) = WithPit(cover);
        Item wood = Give(sim, you, Driftwood, 1);
        Item tinder = Give(sim, you, Tinder, 1);
        Give(sim, you, OtherwildItems.Lighter);
        script.Then(new FeedPitAction(tinder.Id, Direction.East), new FeedPitAction(wood.Id, Direction.East),
            new IgniteAction(Direction.East, OtherwildItems.Lighter));
        sim.RunUntil(Seconds(90));
        Assert.NotNull(sim.FireAt(pit));
        return (sim, you, script, pit);
    }

    [Fact]
    public void ThePit_HoldsItsFire_EvenInDryTallGrassOnAWind()
    {
        var (sim, _, _, pit) = Burning(CoverType.TallGrass);
        sim.SetWeather(new WeatherSettings(WindFrom: Direction.West, WindSpeed: 10));
        sim.RunUntil(Seconds(400));
        Assert.NotNull(sim.FireAt(pit));
        Assert.Single(sim.Fires);
        Assert.Equal(0, sim.TilesBurnt);
        for (int y = 0; y < 40; y++)
            for (int x = 0; x < 40; x++)
                Assert.Equal(CoverType.TallGrass, sim.Cover[new TilePos(x, y)]);
    }

    [Fact]
    public void APitFire_BurnsDownWithItsWood_AndTheGroundStaysAsItWas()
    {
        var (sim, _, _, pit) = Burning(CoverType.TallGrass);
        // 310 steps of fuel: about ten and a half minutes of action time from when it was lit
        sim.RunUntil(Seconds(800));
        Assert.Null(sim.FireAt(pit));
        FirePit cold = Assert.IsType<FirePit>(sim.PitAt(pit));
        Assert.Equal(0, cold.Fuel);
        Assert.False(cold.Tinder);
        Assert.Equal(CoverType.TallGrass, sim.Cover[pit]);
    }

    [Fact]
    public void FeedingABurningPit_KeepsItGoing()
    {
        var (sim, you, script, pit) = Burning();
        Item more = Give(sim, you, Driftwood, 1);
        script.Then(new WaitAction((int)Seconds(300)), new FeedPitAction(more.Id, Direction.East));
        sim.RunUntil(Seconds(800));
        Assert.NotNull(sim.FireAt(pit)); // it would have gone out by now without the second log
        Assert.Equal(0, you.Inventory.Count(Driftwood));
    }

    [Fact]
    public void ATorchHeldToThePitFire_Lights_AndSetsGrassAlightLikeAnyTorch()
    {
        var (sim, you, script, pit) = Burning(CoverType.TallGrass);
        Item torch = Give(sim, you, OtherwildItems.Torch);
        Item lighter = you.Inventory.All.Single(i => i.Kind == OtherwildItems.Lighter);
        int flame = lighter.Amount;
        script.Then(new UseItemAction(torch.Id));
        sim.RunUntil(Seconds(100));
        Assert.True(torch.Lit);
        Assert.Equal(flame, lighter.Amount); // the pit's fire lit it, not the lighter

        var caught = new List<bool>();
        sim.Kindled += (_, _, c) => caught.Add(c);
        script.Then(new IgniteAction(Direction.West, OtherwildItems.Torch));
        sim.RunUntil(Seconds(110));
        Assert.Equal(new[] { true }, caught); // 60 + 70: dry tall grass goes up from a torch
        Assert.NotNull(sim.FireAt(new TilePos(9, 10)));
    }

    [Fact]
    public void PuttingAPitFireOut_LeavesTheWoodItHadntBurnt()
    {
        var (sim, you, script, pit) = Burning();
        Give(sim, you, OtherwildItems.FireExtinguisher);
        script.Then(new ExtinguishAction(Direction.East));
        sim.RunUntil(Seconds(100));
        Assert.Null(sim.FireAt(pit));
        FirePit cold = sim.PitAt(pit)!;
        Assert.True(cold.Fuel > 200, $"only {cold.Fuel} steps of wood left");
        Assert.False(cold.Tinder); // wet now: it needs fresh tinder to light again
    }

    // ---------- saving ----------

    [Fact]
    public void APit_AndItsWood_AreSaved_AndPutBack()
    {
        IslandWorld world = TestIslands.World("Default");
        var features = FeatureIndex.Build(world);
        // by the camp's driftwood: the nearest ground that takes a pit and isn't under the tide now (the spot was once
        // at the waterline and could be awash; since P5b-2 it's above high water where its beach allows, A26)
        SourceInstance planned = SourcePlan.Build(world, TestContent.Registry).All.First(s => s.Kind.Id.Local == "beach-driftwood-line");
        var drive = new PlayerController();
        Simulation first = IslandExpedition.Start(TestContent.NewSession(), world, TestIslands.Chunker("Default"),
            new IslandStart(planned.AnchorX, planned.AnchorY, RunSeed: 9), new PlayerController(), features);
        TilePos? spot = first.SpotOf(first.Sources!.Find(planned.Id)!);
        Assert.True(spot.HasValue, "the camp's driftwood has no spot");
        TilePos? dry = null;
        for (int r = 0; r <= 40 && dry is null; r++)
            for (int dy = -r; dy <= r && dry is null; dy++)
                for (int dx = -r; dx <= r && dry is null; dx++)
                {
                    if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != r)
                        continue;
                    var t = new TilePos(spot!.Value.X + dx, spot.Value.Y + dy);
                    if (first.Map.InBounds(t) && PitRules.Diggable(first.Cover[t]) && !first.Map.IsIndoor(t))
                        dry = t;
                }
        Assert.True(dry.HasValue, "no ground that takes a pit within 40 m of the driftwood");
        var (sx, sy) = first.ToIsland(dry!.Value);
        Simulation sim = IslandExpedition.Start(TestContent.NewSession(), world, TestIslands.Chunker("Default"),
            new IslandStart(sx + 0.5, sy + 0.5, RunSeed: 9), drive, features);
        sim.RunUntilInputNeeded();
        Actor you = sim.Actors.Single();
        Direction? way = null;
        bool found = false;
        var refusals = new List<string>();
        foreach (Direction? d in new Direction?[] { null }.Concat(Directions.All.Select(x => (Direction?)x)))
        {
            TilePos t = d is { } dd ? you.Position.Offset(dd) : you.Position;
            if (sim.DigRefusal(you, t) is not { } why)
            {
                way = d;
                found = true;
                break;
            }
            refusals.Add($"{d?.ToString() ?? "here"}: {why}");
        }
        Assert.True(found, "nowhere to dig by the driftwood: " + string.Join("; ", refusals));
        drive.Pending = new DigPitAction(way);
        sim.RunUntilInputNeeded();
        Item wood = Give(sim, you, Driftwood, 2);
        drive.Pending = new FeedPitAction(wood.Id, way);
        sim.RunUntilInputNeeded();
        FirePit pit = Assert.Single(sim.Pits);
        Assert.Equal(300, pit.Fuel);
        ulong hash = sim.ComputeStateHash();

        byte[] saved = ExpeditionSnapshot.Save(sim.Session);
        Simulation back = ExpeditionSnapshot.Restore(TestContent.NewSession(), ExpeditionSnapshot.Read(saved), world,
            TestIslands.Chunker("Default"), new PlayerController(), features);
        FirePit again = Assert.Single(back.Pits);
        Assert.Equal((pit.X, pit.Y, pit.Fuel, pit.Tinder), (again.X, again.Y, again.Fuel, again.Tinder));
        Assert.Equal(hash, back.ComputeStateHash());
        Assert.Equal(ExpeditionSnapshot.ToJson(sim.Session), ExpeditionSnapshot.ToJson(back.Session));
    }
}
