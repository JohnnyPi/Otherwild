using Otherwild.Content;
using Otherwild.Sim.Actors;
using Otherwild.Sim.ContentIntegration;
using Otherwild.Sim.Core;
using Otherwild.Sim.DemoMode;
using Otherwild.Sim.World;
using Otherwild.Sim.World.Generation;
using Xunit;

namespace Otherwild.Sim.Tests;

/// <summary>
/// Demo mode D2, the survival behaviours: the bot remembers water it has seen and walks back to it, fills and treats its
/// bottles and drinks safe; lays and lights a fire at nightfall (making tinder with its knife if it has none, and near a
/// wood source camping beside it and gathering as it goes, D2b); boils untreated water at its fire with a pot; gathers
/// coconuts from a palm stand it knows when hungry; and hides in thick cover from a threat that's still well off.
/// </summary>
public class DemoSurvivalTests
{
    private static readonly ContentId Driftwood = new("otherwild:ITM-CRF-007");
    private static readonly ContentId Tinder = new("otherwild:ITM-CRF-006");
    private static readonly ContentId Hatchet = new("otherwild:ITM-TOL-012");
    private static readonly ContentId Pot = new("otherwild:ITM-SUR-005");
    private static readonly ContentId Husk = new("otherwild:ITM-CRF-010");

    /// <summary>A bot on a small plain map of grass, in full light (or at an hour of the night), with a kit and needs.</summary>
    private static (Simulation Sim, Actor You, SurvivorBot Bot, List<DecisionRecord> Trace) OnMap(WorldMap map, TilePos at,
        Personality personality, IReadOnlyList<(ContentId, int)> kit, NeedsStart? needs = null, int? hour = null, bool allSeeing = false)
    {
        var trace = new List<DecisionRecord>();
        var sim = new Simulation(TestContent.NewSession(), map, seed: 1);
        sim.SetWeather(WeatherSettings.Clear);
        if (hour is { } h)
            sim.SetTimeOfDay(h);
        else
            sim.AmbientLightPercent = 100;
        var bot = new SurvivorBot(Personalities.Of(personality), (at.X + 0.5, at.Y + 0.5), allSeeing, trace.Add);
        Actor you = sim.AddActor("Survivor", '@', at, Species.Human, bot, Direction.East, loadout: new Loadout("Test survivor", Skills.None, kit));
        sim.UseNeeds(you, needs ?? new NeedsStart(HungerKcal: 0, ThirstMl: 0, AwakeMinutes: 0));
        return (sim, you, bot, trace);
    }

    private static void Play(Simulation sim, Actor you, int seconds)
    {
        long until = sim.CurrentTick + Ticks.FromSeconds(seconds);
        while (sim.CurrentTick < until && !you.IsGone)
            Assert.Equal(StepResult.Acted, sim.Step());
    }

    [Fact]
    public void WaterItHasSeen_IsWalkedTo_AndTheBottleFilledTreatedAndDrunk()
    {
        var map = new WorldMap(40, 12);
        for (int y = 0; y < 12; y++)
            map.Cover[new TilePos(25, y)] = CoverType.ShallowWater; // a stream 20 m off, in sight
        var (sim, you, bot, trace) = OnMap(map, new TilePos(5, 6), Personality.Explorer,
            [(OtherwildItems.Daypack, 1), (OtherwildItems.WaterTablets, 1)], new NeedsStart(ThirstMl: 2500));
        Item bottle = sim.CreateItem(OtherwildItems.WaterBottle, amount: 0);
        Assert.True(sim.GiveItem(you, bottle));
        Assert.Equal(2, sim.NeedStage(you, NeedKind.Thirst));

        Play(sim, you, 90);

        Assert.True(bot.KnownWater >= 1, "it remembers the stream it saw");
        DecisionRecord first = trace[0];
        Assert.Equal("drink", first.Goal);
        Assert.StartsWith("walk to the water", first.Plan[0]);
        Assert.Equal(new[] { "fill the bottles", "treat the water", "drink from the pack" }, first.Plan.Skip(1).ToArray());
        Assert.True(bottle.Amount > 0, "the bottle was filled");
        Assert.False(bottle.Unsafe, "and treated with a tablet");
        Assert.True(you.Needs!.ThirstMl < 2500);
    }

    [Fact]
    public void AtNightfall_ItDigsLaysAndLightsAFire_BesideIt()
    {
        var (sim, you, bot, trace) = OnMap(new WorldMap(30, 20), new TilePos(10, 10), Personality.Cautious,
            [(OtherwildItems.Daypack, 1), (OtherwildItems.Lighter, 1), (Driftwood, 2), (Tinder, 1)], hour: 21);
        Assert.False(sim.AmbientLightPercent >= Simulation.DaylightPercent);

        Play(sim, you, 120);

        DecisionRecord camp = Assert.Single(trace, d => d.Goal == "make camp");
        Assert.Equal(new[] { "dig a fire pit beside it", "lay tinder and wood", "light it", "see it catch" }, camp.Plan.ToArray());
        FirePit pit = Assert.Single(sim.Pits);
        TilePos at = sim.TileOf(pit)!.Value;
        Assert.NotNull(sim.FireAt(at));
        Assert.Equal(1, Math.Max(Math.Abs(at.X - you.Position.X), Math.Abs(at.Y - you.Position.Y))); // it stays beside it
        Assert.Equal(1, bot.KnownPits);
    }

    [Fact]
    public void WithNoTinder_ItShredsAHuskWithItsKnife_ThenLaysAndLightsTheFire()
    {
        var (sim, you, _, trace) = OnMap(new WorldMap(30, 20), new TilePos(10, 10), Personality.Cautious,
            [(OtherwildItems.Daypack, 1), (OtherwildItems.Lighter, 1), (OtherwildItems.Knife, 1), (Husk, 1), (Driftwood, 2)], hour: 21);

        Play(sim, you, 180);

        DecisionRecord camp = Assert.Single(trace, d => d.Goal == "make camp");
        Assert.Equal(new[] { "dig a fire pit beside it", "lay tinder and wood", "light it", "see it catch" }, camp.Plan.ToArray());
        FirePit pit = Assert.Single(sim.Pits);
        Assert.NotNull(sim.FireAt(sim.TileOf(pit)!.Value));
        Assert.Equal(0, you.Inventory.Count(Husk)); // shredded into two handfuls of tinder
        Assert.Equal(1, you.Inventory.Count(Tinder)); // one laid, one left over
    }

    [Fact]
    public void NearAWoodSource_ItDoesntHaulWood_AndAtNightCampsBesideIt_GatheringAsItGoes()
    {
        IslandWorld world = TestIslands.World("Default");
        SourceInstance understory = SourcePlan.Build(world, TestContent.Registry).All
            .First(s => s.Id.Contains(":source.SRC-007:", StringComparison.Ordinal));
        var trace = new List<DecisionRecord>();
        var bot = new SurvivorBot(Personalities.Of(Personality.Cautious), (understory.AnchorX, understory.AnchorY), allSeeing: true, trace: trace.Add);
        // a light, the tools, one log and no tinder
        var kit = new List<(ContentId Kind, int Count)> { (OtherwildItems.Daypack, 1), (OtherwildItems.Lighter, 1), (Hatchet, 1), (OtherwildItems.Knife, 1), (Driftwood, 1) };
        Simulation sim = IslandExpedition.Start(TestContent.NewSession(), world, TestIslands.Chunker("Default"),
            new IslandStart(understory.AnchorX, understory.AnchorY, RunSeed: 5, StartHour: 16), bot, FeatureIndex.Build(world),
            new Loadout("Test survivor", Skills.None, kit));
        sim.SetWeather(WeatherSettings.Clear);
        Actor you = sim.Actors.Single();
        sim.UseNeeds(you, new NeedsStart(HungerKcal: 0, ThirstMl: 0, AwakeMinutes: 0));
        void PlayOn(int seconds)
        {
            long until = sim.CurrentTick + Ticks.FromSeconds(seconds);
            while (sim.CurrentTick < until && !you.IsGone)
            {
                Assert.Equal(StepResult.Acted, sim.Step());
                sim.Session.Island!.Follow(sim, you);
            }
        }

        // the afternoon: the understory gives tinder and wood close by, so nothing to fetch for the night
        PlayOn(60);
        Assert.True(bot.KnownSources >= 1);
        Assert.DoesNotContain(trace, d => d.Goal == "gather firewood");

        // nightfall: it walks to the wood, digs a pit beside it, and lays the fire from it
        sim.SetTimeOfDay(21);
        PlayOn(600);

        DecisionRecord camp = trace.First(d => d.Goal == "make camp");
        Assert.Contains("wood to gather at the", camp.Why, StringComparison.Ordinal);
        Assert.StartsWith("walk to the", camp.Plan[0]);
        Assert.Equal(new[] { "step off the pit", "dig a fire pit beside it" }, camp.Plan.Skip(1).Take(2).ToArray());
        Assert.StartsWith("lay a fire from the", camp.Plan[3]);
        Assert.Equal(new[] { "light it", "see it catch" }, camp.Plan.Skip(4).ToArray());
        Assert.Contains(sim.Pits, p => sim.TileOf(p) is { } t && sim.FireAt(t) is not null);
        Assert.True(sim.Sources!.All.Sum(s => s.Harvests) >= 1, "it gathered at the fire");
    }

    [Fact]
    public void WithAPotAndNoTablets_ItBoilsItsUntreatedWaterAtTheFire()
    {
        var map = new WorldMap(20, 10);
        map.Cover[new TilePos(6, 5)] = CoverType.ShallowWater;
        var drive = new PlayerController();
        var sim = new Simulation(TestContent.NewSession(), map, seed: 1);
        sim.SetWeather(WeatherSettings.Clear);
        sim.AmbientLightPercent = 100;
        Actor you = sim.AddActor("Survivor", '@', new TilePos(5, 5), Species.Human, drive, Direction.East,
            loadout: new Loadout("Test survivor", Skills.None, [(OtherwildItems.Daypack, 1), (OtherwildItems.Lighter, 1), (Driftwood, 2), (Tinder, 1), (Pot, 1)]));
        sim.UseNeeds(you, new NeedsStart(HungerKcal: 0, ThirstMl: 0, AwakeMinutes: 0));
        Item bottle = sim.CreateItem(OtherwildItems.WaterBottle, amount: 0);
        Assert.True(sim.GiveItem(you, bottle));
        sim.RunUntilInputNeeded();

        // by hand: fill the bottle at the stream (untreated), and make a fire to the south
        void Do(ActorAction action)
        {
            drive.Pending = action;
            sim.RunUntilInputNeeded();
        }
        Do(new FillAction(bottle.Id, Direction.East));
        Do(new DigPitAction(Direction.South));
        Do(new FeedPitAction(you.Inventory.All.First(i => i.Kind == Tinder).Id, Direction.South));
        Do(new FeedPitAction(you.Inventory.All.First(i => i.Kind == Driftwood).Id, Direction.South));
        Do(new IgniteAction(Direction.South, OtherwildItems.Lighter));
        Assert.True(bottle.Unsafe);
        Assert.NotNull(sim.FireAt(new TilePos(5, 6)));

        var trace = new List<DecisionRecord>();
        var bot = new SurvivorBot(Personalities.Of(Personality.Tinkerer), (5.5, 5.5), trace: trace.Add);
        sim.SetController(you, bot);
        Play(sim, you, 400);

        DecisionRecord cook = Assert.Single(trace, d => d.Goal == "cook" && d.Plan.Count == 3);
        Assert.Equal("boil the water in the water bottle", cook.Plan[0]);
        Assert.False(bottle.Unsafe, "boiled safe");
        Assert.Contains(bottle, you.Inventory.All); // and taken back from the fire
    }

    [Fact]
    public void Hungry_ItWalksToAPalmStandItKnows_GathersCoconuts_AndEats()
    {
        IslandWorld world = TestIslands.World("Default");
        SourceInstance palms = SourcePlan.Build(world, TestContent.Registry).All
            .First(s => s.Id.Contains(":source.SRC-004:", StringComparison.Ordinal));
        var trace = new List<DecisionRecord>();
        var bot = new SurvivorBot(Personalities.Of(Personality.Cautious), (palms.AnchorX, palms.AnchorY), allSeeing: true, trace: trace.Add);
        var kit = CharacterSpec.DefaultKit.Where(k => k.Kind != OtherwildItems.EnergyBar).ToList();
        Simulation sim = IslandExpedition.Start(TestContent.NewSession(), world, TestIslands.Chunker("Default"),
            new IslandStart(palms.AnchorX, palms.AnchorY, RunSeed: 5), bot, FeatureIndex.Build(world), new Loadout("Test survivor", Skills.None, kit));
        Actor you = sim.Actors.Single();
        sim.UseNeeds(you, new NeedsStart(HungerKcal: 4500));
        Assert.Equal(2, sim.NeedStage(you, NeedKind.Hunger));
        Assert.True(you.Inventory.Has(Hatchet));

        long until = sim.CurrentTick + Ticks.FromSeconds(300);
        while (sim.CurrentTick < until && !you.IsGone)
        {
            Assert.Equal(StepResult.Acted, sim.Step());
            sim.Session.Island!.Follow(sim, you);
        }

        DecisionRecord eat = trace[0];
        Assert.Equal("eat", eat.Goal);
        Assert.StartsWith("walk to the coconut palm stand", eat.Plan[0]);
        Assert.Equal(new[] { "gather from the coconut palm stand", "eat from the pack" }, eat.Plan.Skip(1).ToArray());
        Assert.True(you.Needs!.HungerKcal < 4500, "it ate");
        Assert.True(sim.Sources!.All.Where(s => s.Kind.Id == palms.Kind.Id).Sum(s => s.Harvests) >= 1, "from a palm stand");
    }

    [Fact]
    public void AThreatStillWellOff_SendsItIntoThickCover_ToKeepStill()
    {
        var map = new WorldMap(40, 20);
        for (int y = 7; y <= 13; y++)
            for (int x = 2; x <= 5; x++)
                map.Cover[new TilePos(x, y)] = CoverType.DenseJungle;
        var (sim, you, bot, trace) = OnMap(map, new TilePos(8, 10), Personality.Cautious, [(OtherwildItems.Daypack, 1)], allSeeing: true);
        sim.AddActor("Raptor", 'r', new TilePos(30, 10), Species.Raptor, new HoldStillController(), Direction.West);

        Play(sim, you, 30);

        DecisionRecord flee = trace[0];
        Assert.Equal("flee", flee.Goal);
        Assert.Equal(new[] { "hide in the thick jungle", "keep still" }, flee.Plan.ToArray());
        Assert.Equal(CoverType.DenseJungle, sim.Cover[you.Position]);
    }
}
