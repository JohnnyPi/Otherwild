using System.Text.Json.Nodes;
using Otherwild.Content;
using Otherwild.Sim.Actors;
using Otherwild.Sim.Core;
using Otherwild.Sim.Events;
using Otherwild.Sim.Power;
using Otherwild.Sim.World;
using static Otherwild.Sim.Snapshots.SnapshotJson;

namespace Otherwild.Sim;

/// <summary>
/// Devices (P5d): machines from the content packs placed in the island's rooms (<c>DevicePlan</c>),
/// for now the main pump's power controller in the coastal service yard's pump house. Two separate actions work one:
/// <b>fitting a part</b> moves that very item from what you carry into the device, for good (it settles once under the
/// device's and the item's IDs), and <b>switching it on</b> needs every part in and, if its kind needs power, its
/// facility's power. Switched on, it runs while the power lasts, stops when the power goes (still switched on) and runs
/// again when the power comes back. While it runs it projects its kind's facts (<c>lit(self)</c>) for quests to read
/// (<see cref="Facts"/>); nothing reads them to change the world. The main pump runs the pump house's tap: water you can
/// drink and fill from there, untreated (contracts §9: the pump moves water and never makes it safe).
/// </summary>
public sealed partial class Simulation
{
    /// <summary>The handler of a device that takes parts and is then switched on under its power gate.</summary>
    public const string DeviceHandler = "device.install_and_activate";

    private readonly List<WorldDevice> _worldDevices = new();

    /// <summary>Someone fitted a part into a device: the item they carried is in it now.</summary>
    public event Action<Actor, WorldDevice, Item>? PartInstalled;

    /// <summary>Someone switched a device on (true) or off.</summary>
    public event Action<Actor, WorldDevice, bool>? DeviceSwitched;

    /// <summary>A device started running: switched on with power, or its power came back (no actor then).</summary>
    public event Action<Actor?, WorldDevice>? DeviceActivated;

    /// <summary>A device stopped running: switched off, or its power went (no actor then, and true).</summary>
    public event Action<Actor?, WorldDevice, bool>? DeviceDeactivated;

    /// <summary>The island's devices, in plan order (empty until <see cref="UseDevices"/>).</summary>
    public IReadOnlyList<WorldDevice> WorldDevices => _worldDevices;

    /// <summary>Takes the island's devices as <c>DevicePlan.Build</c> placed them. Once per run, before play.</summary>
    public void UseDevices(IReadOnlyList<WorldDevice> devices)
    {
        ArgumentNullException.ThrowIfNull(devices);
        if (_worldDevices.Count > 0)
            throw new InvalidOperationException("This run already has its devices.");
        _worldDevices.AddRange(devices);
    }

    /// <summary>The devices an actor can work now: those whose room they stand in, on the ground.</summary>
    public IReadOnlyList<WorldDevice> DevicesWithinReach(Actor actor)
    {
        ArgumentNullException.ThrowIfNull(actor);
        if (_worldDevices.Count == 0 || actor.IsGone || actor.OnDeck)
            return Array.Empty<WorldDevice>();
        var (x, y) = ToIsland(actor.Position);
        return _worldDevices.Where(d => d.Contains(x, y)).ToList();
    }

    /// <summary>The facility on the power network a device draws on: the one of its room's kind whose compound holds it.</summary>
    public PowerSite? PowerSiteOf(WorldDevice device)
    {
        ArgumentNullException.ThrowIfNull(device);
        if (Power is null)
            return null;
        long cx = (device.Room.X0 + device.Room.X1) / 2, cy = (device.Room.Y0 + device.Room.Y1) / 2;
        PowerSite? any = null;
        foreach (PowerSite site in Power.Sites)
        {
            if (!site.Contains(cx, cy))
                continue;
            if (site.Kind == device.Room.Kind)
                return site;
            any ??= site;
        }
        return any;
    }

    /// <summary>Why a device's power wouldn't run it now, or null if it would (or it needs none).</summary>
    public string? DevicePowerRefusal(WorldDevice device)
    {
        ArgumentNullException.ThrowIfNull(device);
        if (device.Kind.Power != "available")
            return null;
        if (PowerSiteOf(device) is not { } site)
            return "there's no power supply here";
        return site.Powered ? null : $"there's no power at the {site.Name.ToLowerInvariant()}";
    }

    /// <summary>Why an actor couldn't fit this carried item into a device now, or null if they could.</summary>
    public string? InstallRefusal(Actor actor, WorldDevice device, int itemId)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(device);
        if (!HasHands(actor))
            return "it can't do that";
        if (!DevicesWithinReach(actor).Contains(device))
            return $"you need to be at the {device.Name}";
        if (actor.Inventory.Find(itemId) is not { } item)
            return "you don't have that";
        if (!device.Takes(item.Kind))
            return $"the {item.Def.Name} doesn't fit the {device.Name}";
        if (device.HasAll(item.Kind))
            return $"the {device.Name} already has its {item.Def.Name}";
        if (item.Broken)
            return $"the {item.Def.Name} is broken";
        return null;
    }

    /// <summary>Why an actor couldn't switch a device on (or off) now, or null if they could.</summary>
    public string? SwitchRefusal(Actor actor, WorldDevice device, bool on)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(device);
        if (!HasHands(actor))
            return "it can't do that";
        if (!DevicesWithinReach(actor).Contains(device))
            return $"you need to be at the {device.Name}";
        if (!on)
            return device.SwitchedOn ? null : $"the {device.Name} is already off";
        if (device.SwitchedOn)
            return $"the {device.Name} is already on";
        if (device.MissingPart is { } missing)
            return $"it needs {Quantity(missing.Item, missing.Quantity - device.Installed.Count(i => i.Kind == missing.Item))}";
        return DevicePowerRefusal(device);
    }

    private WorldDevice? DeviceOf(int index) => index >= 0 && index < _worldDevices.Count ? _worldDevices[index] : null;

    /// <summary>Fits a carried part into a device: that item, for good. Settles once under the device's and the item's IDs.</summary>
    private int InstallPart(Actor actor, int deviceIndex, int itemId)
    {
        if (DeviceOf(deviceIndex) is not { } device)
            return Refuse(actor, "there's nothing like that here");
        if (InstallRefusal(actor, device, itemId) is { } why)
            return Refuse(actor, why);
        Item carried = actor.Inventory.Find(itemId)!;
        Item part = carried;
        if (carried.Def.Stacks && carried.Amount > 1)
        {
            carried.Amount -= 1; // one from the stack
            part = CreateItem(carried.Kind, 1);
        }
        else
            actor.Inventory.Remove(carried);
        device.InstalledList.Add(part);
        actor.LastMovedTick = CurrentTick;
        Session.CommitOnce($"{device.Id}/installed/{SimEventPayload.ItemRef(part)}", () => Emit(new PartInstalledPayload(actor, device, part)));
        return Math.Max(1, DeviceRules.InstallTicks * NeedEffectsOf(actor).HandsPercent / 100);
    }

    /// <summary>Switches a device on (it runs at once: the power was checked) or off.</summary>
    private int SwitchDevice(Actor actor, int deviceIndex, bool on)
    {
        if (DeviceOf(deviceIndex) is not { } device)
            return Refuse(actor, "there's nothing like that here");
        if (SwitchRefusal(actor, device, on) is { } why)
            return Refuse(actor, why);
        device.SwitchedOn = on;
        Emit(new DeviceSwitchedPayload(actor, device, on));
        if (on)
        {
            device.Running = true;
            Emit(new DeviceActivatedPayload(actor, device));
        }
        else if (device.Running)
        {
            device.Running = false;
            Emit(new DeviceDeactivatedPayload(actor, device, false));
        }
        actor.LastMovedTick = CurrentTick;
        return Math.Max(1, DeviceRules.SwitchTicks * NeedEffectsOf(actor).HandsPercent / 100);
    }

    /// <summary>Devices switched on follow their power: they stop when it goes and run again when it comes back.</summary>
    private void AdvanceDevices()
    {
        foreach (WorldDevice device in _worldDevices)
        {
            if (!device.SwitchedOn)
                continue;
            bool powered = DevicePowerRefusal(device) is null;
            if (powered == device.Running)
                continue;
            device.Running = powered;
            if (powered)
                Emit(new DeviceActivatedPayload(null, device));
            else
                Emit(new DeviceDeactivatedPayload(null, device, true));
        }
    }

    /// <summary>
    /// A fact as the projection writes it, in the form narrative facts share (<see cref="IdRules.IsFact"/>, step 2.6):
    /// <c>lit(wi:…)</c>, or the bare name when there are no arguments.
    /// </summary>
    public static string Fact(string predicate, params string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);
        return args.Length == 0 ? predicate : $"{predicate}({string.Join(",", args)})";
    }

    /// <summary>
    /// The facts the world's devices project now, sorted: <c>installed(&lt;part&gt;,&lt;device&gt;)</c> for each part
    /// fitted, and each of an active device's kind's facts with <c>self</c> as its <c>WorldInstanceId</c>. Read-only:
    /// worked out from the state each time, so nothing here is saved or can be set.
    /// </summary>
    public IReadOnlyList<string> Facts()
    {
        var facts = new SortedSet<string>(StringComparer.Ordinal);
        foreach (WorldDevice device in _worldDevices)
        {
            foreach (Item part in device.Installed)
                facts.Add(Fact("installed", SimEventPayload.ItemRef(part), device.Id));
            if (device.State != DeviceState.Active)
                continue;
            foreach (FactProjection projected in device.Kind.FactsWhenActive)
                facts.Add(Fact(projected.Predicate, projected.Args.Select(a => a == "self" ? device.Id : a).ToArray()));
        }
        return facts.ToList();
    }

    /// <summary>Whether a running device's tap is at this tile: anywhere in its tap room.</summary>
    public bool TapRunsAt(TilePos tile)
    {
        if (_worldDevices.Count == 0)
            return false;
        foreach (WorldDevice device in _worldDevices)
        {
            if (!device.Running || device.TapRoom is not { } tap)
                continue;
            var (x, y) = ToIsland(tile);
            if (tap.Contains(x, y))
                return true;
        }
        return false;
    }

    // ---------- saving ----------

    /// <summary>The devices play has changed, in plan order: their parts (the items themselves), switch and running.</summary>
    private JsonArray SaveDevices() =>
        new(_worldDevices.Where(d => d.Changed).Select(d => (JsonNode?)new JsonObject
        {
            ["id"] = d.Id,
            ["parts"] = new JsonArray(d.Installed.Select(i => (JsonNode?)WriteItem(i)).ToArray()),
            ["on"] = d.SwitchedOn,
            ["running"] = d.Running,
        }).ToArray());

    /// <summary>Puts back what play did to the devices (a save from before devices existed did nothing).</summary>
    private void LoadDevices(JsonArray? devices, HashSet<int> seen, int made)
    {
        foreach (WorldDevice device in _worldDevices)
        {
            device.InstalledList.Clear();
            device.SwitchedOn = false;
            device.Running = false;
        }
        if (devices is null)
            return;
        var loaded = new HashSet<string>(StringComparer.Ordinal);
        foreach (JsonNode? node in devices)
        {
            JsonObject o = Obj(node, "a device");
            string id = Val<string>(o, "id");
            WorldDevice device = _worldDevices.Find(d => d.Id == id) ?? throw Bad($"there's no device {id} on this island");
            if (!loaded.Add(id))
                throw Bad($"device {id} is saved twice");
            foreach (JsonNode? saved in Arr(o, "parts"))
            {
                Item part = ReadItem(saved, Catalog, seen, made);
                if (!device.Takes(part.Kind) || device.HasAll(part.Kind))
                    throw Bad($"device {id} has {part.Kind.Value} fitted, which it doesn't take");
                device.InstalledList.Add(part);
            }
            device.SwitchedOn = Val<bool>(o, "on");
            device.Running = Val<bool>(o, "running");
            if (device.Running && (!device.SwitchedOn || !device.PartsIn))
                throw Bad($"device {id} is running without being switched on with its parts in");
        }
    }

    /// <summary>The devices, for the state hash: nothing is added while play hasn't touched them, so other runs keep their hashes.</summary>
    private void AddDevicesTo(StateHasher hasher)
    {
        foreach (WorldDevice device in _worldDevices)
        {
            if (!device.Changed)
                continue;
            hasher.Add(device.Id).Add(device.Installed.Count).Add(device.SwitchedOn ? 1 : 0).Add(device.Running ? 1 : 0);
            foreach (Item part in device.Installed)
                AddItem(hasher, part);
        }
    }
}
