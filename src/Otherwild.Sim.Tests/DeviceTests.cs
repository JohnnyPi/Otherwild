using Otherwild.Content;
using Otherwild.Sim.Actors;
using Otherwild.Sim.ContentIntegration;
using Otherwild.Sim.Events;
using Otherwild.Sim.Power;
using Otherwild.Sim.Snapshots;
using Otherwild.Sim.World;
using Otherwild.Sim.World.Generation;
using Xunit;

namespace Otherwild.Sim.Tests;

/// <summary>
/// P5d: install and activate. The one main pump regulator lies locked away in the coastal service yard's parts store,
/// and nothing makes another; the main pump's power controller stands in the pump house. Only the regulator fits, and
/// that very item goes in, once. Switching on needs the regulator and the yard's power; running, the controller
/// projects <c>lit(self)</c>, stops when the power goes and runs again when it's back; the pump house tap runs while it
/// does, with untreated water. All of it is saved.
/// </summary>
public class DeviceTests
{
    private static readonly ContentId Regulator = new("otherwild:main-pump-regulator");
    private static readonly ContentId Controller = new("otherwild:main-pump-power-controller");
    private static readonly ContentId Cabinet = new("otherwild:cabinet");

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

    private static Item Give(Simulation sim, Actor actor, ContentId kind, int? amount = null)
    {
        Item item = sim.CreateItem(kind, amount);
        Assert.True(sim.GiveItem(actor, item), $"couldn't give {kind}");
        return item;
    }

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

    private static Simulation Restore(Simulation sim, PlayerController drive) =>
        ExpeditionSnapshot.Restore(TestContent.NewSession(), ExpeditionSnapshot.Read(ExpeditionSnapshot.Save(sim.Session)), TestIslands.World(Island),
            TestIslands.Chunker(Island), drive, Features.Value);

    private static string Lit(WorldDevice device) => Simulation.Fact("lit", device.Id);

    private static PowerSite YardPower(Simulation sim, WorldDevice device)
    {
        PowerSite? site = sim.PowerSiteOf(device);
        Assert.NotNull(site);
        return site;
    }

    /// <summary>Gives the yard power as a player could have: its generator running (or its batteries charged), its main switch on.</summary>
    private static void PowerUp(Simulation sim, PowerSite site)
    {
        PowerGrid grid = sim.Power!;
        if (grid.GeneratorOf(site) is { } generator)
            PowerGrid.SetGenerator(generator, GeneratorState.Running, generator.TankCentilitres);
        else
        {
            BatteryBank battery = grid.BatteryOf(site) ?? throw new InvalidOperationException("the yard has no generator and no batteries");
            PowerGrid.SetBattery(battery, battery.CapacityWh, inverterOn: true);
        }
        PowerGrid.SetBoard(site, on: true, autoBackup: false);
    }

    /// <summary>Takes the yard's power away: its main switch off, whatever is running.</summary>
    private static void PowerDown(PowerSite site) => PowerGrid.SetBoard(site, on: false, autoBackup: false);

    /// <summary>At the controller with the regulator in and the yard's power on, and (by default) the pump switched on.</summary>
    private static (Simulation Sim, PlayerController Drive, Actor You, WorldDevice Device, PowerSite Yard) Running(bool switchOn = true)
    {
        var (sim, drive, you, _) = AtTheYards("Controller room");
        WorldDevice device = Assert.Single(sim.WorldDevices);
        PowerSite yard = YardPower(sim, device);
        Item regulator = Give(sim, you, Regulator);
        Do(sim, drive, new InstallPartAction(device.Index, regulator.Id));
        PowerUp(sim, yard);
        Do(sim, drive, new WaitAction(700)); // the network's next minute
        Assert.True(yard.Powered);
        if (switchOn)
        {
            Do(sim, drive, new SwitchDeviceAction(device.Index, true));
            Assert.True(device.Running);
        }
        return (sim, drive, you, device, yard);
    }

    /// <summary>A tile inside a room where someone could stand.</summary>
    private static TilePos StandableIn(Simulation sim, IndexedRoom room)
    {
        for (int y = room.Y0 + 1; y < room.Y1; y++)
        {
            for (int x = room.X0 + 1; x < room.X1; x++)
            {
                TilePos t = sim.FromIsland(x, y);
                if (sim.Map.InBounds(t) && !sim.Map.CoverAt(t).BlocksMovement && sim.ActorAt(t) is null && sim.RoomAt(t)?.Id == room.Id)
                    return t;
            }
        }
        throw new InvalidOperationException($"there's nowhere to stand in the {room.Name}");
    }

    // ---------- where things are ----------

    [Fact]
    public void TheRegulator_LiesLockedAwayInTheYardsPartsStore_TheOnlyOne_AndNothingMakesIt()
    {
        IslandWorld world = TestIslands.World(Island);
        ItemLedger ledger = ItemPlan.Build(world, runSeed: 9, items: TestContent.Catalog);
        WorldItem lying = Assert.Single(ledger.All, l => l.Item.SelfAndNested().Any(i => i.Kind == Regulator));
        Item regulator = Assert.Single(lying.Item.SelfAndNested(), i => i.Kind == Regulator);
        Item cabinet = lying.Item;
        Assert.NotSame(regulator, cabinet); // inside something
        Assert.Equal(Cabinet, cabinet.Kind);
        Assert.True(cabinet.Locked);
        Assert.Equal(1, cabinet.Level);
        IndexedRoom? room = Rooms.Value.At(lying.X, lying.Y);
        Assert.NotNull(room);
        Assert.Equal(("Parts store", "yard"), (room.Name, room.Kind));
        Assert.Equal(room.Place, cabinet.Tag); // the yard's keycards open it
        Assert.DoesNotContain(TestContent.Registry.All<RecipeDefinition>(), r => r.Outputs.Concat(r.Byproducts).Any(o => o.Item == Regulator));
    }

    [Fact]
    public void TheController_StandsInThePumpHouse_WithAStableId_AndWithoutItsRegulator()
    {
        var (sim, _, you, room) = AtTheYards("Controller room");
        WorldDevice device = Assert.Single(sim.WorldDevices);
        Assert.Equal(Controller, device.Kind.Id);
        Assert.Equal(IslandGen.InstanceId(TestIslands.World(Island).Params.Seed, "device.DEV-ADM-001:0"), device.Id);
        Assert.Equal(room.Id, device.Room.Id);
        Assert.NotNull(device.TapRoom);
        Assert.Equal("Pump room", device.TapRoom.Name);
        Assert.Equal(room.Building, device.TapRoom.Building);
        Assert.Same(device, Assert.Single(sim.DevicesWithinReach(you)));
        Assert.Equal(DeviceState.Offline, device.State);
        Assert.Empty(device.Installed);
        Assert.Empty(sim.Facts());
        Assert.Equal("it needs a main pump regulator", sim.SwitchRefusal(you, device, on: true));
        Assert.Equal("the main pump power controller is already off", sim.SwitchRefusal(you, device, on: false));
    }

    // ---------- install ----------

    [Fact]
    public void OnlyTheRegulatorFits_AndThatVeryItemGoesIn_Once()
    {
        var (sim, drive, you, _) = AtTheYards("Controller room");
        WorldDevice device = Assert.Single(sim.WorldDevices);
        Item bar = Give(sim, you, OtherwildItems.Crowbar);
        Assert.Equal("the crowbar doesn't fit the main pump power controller", sim.InstallRefusal(you, device, bar.Id));
        Item regulator = Give(sim, you, Regulator);
        Assert.Null(sim.InstallRefusal(you, device, regulator.Id));

        long before = sim.CurrentTick;
        Do(sim, drive, new InstallPartAction(device.Index, regulator.Id));
        Assert.Null(you.Inventory.Find(regulator.Id));
        Assert.Same(regulator, Assert.Single(device.Installed)); // the same instance, in the controller now
        Assert.Equal(DeviceState.Ready, device.State);
        Assert.True(sim.CurrentTick - before >= DeviceRules.InstallTicks, $"fitting it took {sim.CurrentTick - before} ticks");
        Assert.Equal(new[] { Simulation.Fact("installed", SimEventPayload.ItemRef(regulator), device.Id) }, sim.Facts());
        SimEvent fitted = Assert.Single(sim.Session.Events.Recent, e => e.Type == PartInstalledPayload.TypeName);
        Assert.Equal(new[] { SimEventPayload.ItemRef(regulator), device.Id }, fitted.Subjects);
        Assert.Equal($"{device.Id}/installed/{SimEventPayload.ItemRef(regulator)}", fitted.Cause);

        // a second one (made here: the island has only the one) finds the place taken, and stays with you
        Item another = Give(sim, you, Regulator);
        Assert.Equal("the main pump power controller already has its main pump regulator", sim.InstallRefusal(you, device, another.Id));
        Do(sim, drive, new InstallPartAction(device.Index, another.Id));
        Assert.NotNull(you.Inventory.Find(another.Id));
        Assert.Same(regulator, Assert.Single(device.Installed));
        Assert.Single(sim.Session.Events.Recent, e => e.Type == PartInstalledPayload.TypeName);
    }

    // ---------- activate ----------

    [Fact]
    public void ItSwitchesOn_OnlyWithItsRegulatorAndTheYardsPower_AndThenProjectsLit()
    {
        var (sim, drive, you, _) = AtTheYards("Controller room");
        WorldDevice device = Assert.Single(sim.WorldDevices);
        PowerSite yard = YardPower(sim, device);
        Assert.Equal("yard", yard.Kind);
        PowerDown(yard);
        Do(sim, drive, new WaitAction(700));
        Assert.False(yard.Powered);

        Assert.Equal("it needs a main pump regulator", sim.SwitchRefusal(you, device, on: true));
        Item regulator = Give(sim, you, Regulator);
        Do(sim, drive, new InstallPartAction(device.Index, regulator.Id));
        Assert.Equal($"there's no power at the {yard.Name.ToLowerInvariant()}", sim.SwitchRefusal(you, device, on: true));
        Do(sim, drive, new SwitchDeviceAction(device.Index, true));
        Assert.False(device.SwitchedOn);
        Assert.DoesNotContain(Lit(device), sim.Facts());

        PowerUp(sim, yard);
        Do(sim, drive, new WaitAction(700));
        Assert.True(yard.Powered);
        Assert.Null(sim.SwitchRefusal(you, device, on: true));
        Do(sim, drive, new SwitchDeviceAction(device.Index, true));
        Assert.True(device.SwitchedOn);
        Assert.True(device.Running);
        Assert.Equal(DeviceState.Active, device.State);
        Assert.Contains(Lit(device), sim.Facts());
        SimEvent on = Assert.Single(sim.Session.Events.Recent, e => e.Type == DeviceActivatedPayload.TypeName);
        Assert.Equal(SimEventPayload.ActorRef(you), on.Actor);
        Assert.Equal(new[] { device.Id }, on.Subjects);
        Assert.Equal("the main pump power controller is already on", sim.SwitchRefusal(you, device, on: true));
    }

    [Fact]
    public void Running_ItStopsWhenThePowerGoes_AndRunsAgainWhenItsBack_UntilSwitchedOff()
    {
        var (sim, drive, you, device, yard) = Running();

        PowerDown(yard);
        Do(sim, drive, new WaitAction(700));
        Assert.True(device.SwitchedOn);
        Assert.False(device.Running);
        Assert.Equal(DeviceState.Ready, device.State);
        Assert.DoesNotContain(Lit(device), sim.Facts());
        var stopped = Assert.IsType<DeviceDeactivatedPayload>(Assert.Single(sim.Session.Events.Recent, e => e.Type == DeviceDeactivatedPayload.TypeName).Payload);
        Assert.True(stopped.PowerLost);
        Assert.Null(stopped.Actor);

        PowerUp(sim, yard);
        Do(sim, drive, new WaitAction(700));
        Assert.True(device.Running);
        Assert.Contains(Lit(device), sim.Facts());
        Assert.Equal(2, sim.Session.Events.Recent.Count(e => e.Type == DeviceActivatedPayload.TypeName));

        Do(sim, drive, new SwitchDeviceAction(device.Index, false));
        Assert.False(device.SwitchedOn);
        Assert.False(device.Running);
        Assert.DoesNotContain(Lit(device), sim.Facts());
        Assert.Contains(sim.Facts(), f => f.StartsWith("installed(", StringComparison.Ordinal)); // the regulator stays in
        Do(sim, drive, new SwitchDeviceAction(device.Index, true));
        Assert.Contains(Lit(device), sim.Facts());
        Assert.All(sim.Facts(), f => Assert.True(IdRules.IsFact(f), $"{f} isn't in the one fact form")); // step 2.6
        Assert.Equal("the main pump power controller is already off", sim.SwitchRefusal(you, device, on: false));
    }

    [Fact]
    public void ThePumpHouseTap_RunsWhileThePumpDoes_AndItsWaterIsUntreated()
    {
        var (sim, drive, you, device, _) = Running(switchOn: false);
        IndexedRoom tapRoom = device.TapRoom!;
        TilePos spot = StandableIn(sim, tapRoom);
        Assert.Equal(WaterSource.None, sim.WaterSourceAt(spot));

        var script = new Script();
        Actor helper = sim.AddActor("Helper", 'h', spot, Species.Human, script, loadout: WithPack);
        Item canteen = Give(sim, helper, OtherwildItems.Canteen, 0);
        script.Then(new FillAction(canteen.Id));
        Do(sim, drive, new WaitAction(1500));
        Assert.Equal(0, canteen.Amount); // no water here yet

        Do(sim, drive, new SwitchDeviceAction(device.Index, true));
        Assert.True(sim.TapRunsAt(spot));
        Assert.Equal(WaterSource.Fresh, sim.WaterSourceAt(spot));
        Assert.Equal(WaterSource.None, sim.WaterSourceAt(you.Position)); // the tap is the pump room's
        script.Then(new FillAction(canteen.Id));
        Do(sim, drive, new WaitAction(3000));
        Assert.Equal(canteen.Def.MaxAmount, canteen.Amount);
        Assert.True(canteen.Unsafe); // the pump moves water; it never makes it safe

        Do(sim, drive, new SwitchDeviceAction(device.Index, false));
        Assert.Equal(WaterSource.None, sim.WaterSourceAt(spot));
    }

    // ---------- saving ----------

    [Fact]
    public void TheController_IsSaved_ItsRegulatorAndSwitch_AndPlaysOnTheSame()
    {
        var (sim, drive, _, device, yard) = Running();
        Item regulator = device.Installed[0];

        var drive2 = new PlayerController();
        Simulation back = Restore(sim, drive2);
        WorldDevice again = Assert.Single(back.WorldDevices);
        Assert.Equal((device.Id, true, true, DeviceState.Active), (again.Id, again.SwitchedOn, again.Running, again.State));
        Assert.Equal(regulator.Id, Assert.Single(again.Installed).Id);
        Assert.Equal(sim.Facts(), back.Facts());
        Assert.Equal(sim.ComputeStateHash(), back.ComputeStateHash());
        Assert.Equal(ExpeditionSnapshot.ToJson(sim.Session), ExpeditionSnapshot.ToJson(back.Session));

        // both play on alike: the power goes, and both pumps stop
        PowerDown(yard);
        PowerDown(YardPower(back, again));
        Do(sim, drive, new WaitAction(700));
        Do(back, drive2, new WaitAction(700));
        Assert.False(device.Running);
        Assert.False(again.Running);
        Assert.Equal(sim.ComputeStateHash(), back.ComputeStateHash());

        // saved switched on but stopped, with the regulator in: put back the same
        Simulation third = Restore(back, new PlayerController());
        WorldDevice stopped = Assert.Single(third.WorldDevices);
        Assert.Equal((true, false, DeviceState.Ready), (stopped.SwitchedOn, stopped.Running, stopped.State));
        Assert.Equal(ExpeditionSnapshot.ToJson(back.Session), ExpeditionSnapshot.ToJson(third.Session));
    }
}
