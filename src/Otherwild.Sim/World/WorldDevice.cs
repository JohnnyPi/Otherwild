using Otherwild.Content;
using Otherwild.Sim.Actors;
using Otherwild.Sim.World.Generation;

namespace Otherwild.Sim.World;

/// <summary>
/// What a placed device is doing (P5d), in the content's own words (<c>states: [offline, ready, active]</c>): offline
/// while a part it needs is missing, ready with its parts in, active while it runs.
/// </summary>
public enum DeviceState : byte
{
    Offline,
    Ready,
    Active,
}

/// <summary>
/// One placed device (contracts §2, a <c>DeviceInstance</c>; P5d): a machine of a content kind standing in a room, worked
/// from inside the room. Its <see cref="Id"/> is a <c>WorldInstanceId</c>, the same every time the island is generated.
/// Play fits its parts (the same instances, for good) and switches it on and off; it runs while it's switched on and,
/// if its kind needs power, while its facility has power. What play has changed is saved; the rest comes from the plan.
/// </summary>
public sealed class WorldDevice
{
    private readonly List<Item> _installed = new();

    internal WorldDevice(int index, string id, DeviceDefinition kind, IndexedRoom room, IndexedRoom? tapRoom)
    {
        Index = index;
        Id = id;
        Kind = kind;
        Room = room;
        TapRoom = tapRoom;
    }

    /// <summary>Its place in the sim's list: the handle actions use. Never saved; the <see cref="Id"/> is.</summary>
    public int Index { get; }

    /// <summary>Its <c>WorldInstanceId</c> (<c>wi:0000000c:g2:device.DEV-ADM-001:0</c>).</summary>
    public string Id { get; }

    public DeviceDefinition Kind { get; }

    /// <summary>"main pump power controller": lower case, for sentences.</summary>
    public string Name => Kind.Name.ToLowerInvariant();

    /// <summary>The room it stands in: it's worked from anywhere inside.</summary>
    public IndexedRoom Room { get; }

    /// <summary>The room whose tap runs while it does (the pump house's pump room for the main pump), or null.</summary>
    public IndexedRoom? TapRoom { get; }

    /// <summary>The parts fitted, in the order they went in: the same instances that were carried.</summary>
    public IReadOnlyList<Item> Installed => _installed;

    internal List<Item> InstalledList => _installed;

    /// <summary>Switched on by someone. It runs only while this holds and its power does.</summary>
    public bool SwitchedOn { get; internal set; }

    /// <summary>Running now: switched on, with its parts in and the power it needs.</summary>
    public bool Running { get; internal set; }

    /// <summary>The first part it still lacks, or null when every part is in.</summary>
    public ItemQuantity? MissingPart =>
        Kind.RequiredParts.FirstOrDefault(p => _installed.Count(i => i.Kind == p.Item) < p.Quantity);

    public bool PartsIn => MissingPart is null;

    public DeviceState State => !PartsIn ? DeviceState.Offline : Running ? DeviceState.Active : DeviceState.Ready;

    /// <summary>Whether it takes parts of this kind at all.</summary>
    public bool Takes(ContentId kind) => Kind.RequiredParts.Any(p => p.Item == kind);

    /// <summary>Whether it has all it takes of this kind already.</summary>
    public bool HasAll(ContentId kind) =>
        Kind.RequiredParts.Where(p => p.Item == kind).Sum(p => p.Quantity) <= _installed.Count(i => i.Kind == kind);

    /// <summary>Whether play has changed it from how the island left it: only then is it saved and hashed.</summary>
    public bool Changed => _installed.Count > 0 || SwitchedOn || Running;

    /// <summary>Whether a place in island metres is in its room.</summary>
    public bool Contains(long x, long y) => Room.Contains(x, y);
}

/// <summary>How long working a device takes. First guesses for tuning.</summary>
public static class DeviceRules
{
    /// <summary>Fitting a part: opening the panel, seating it, making it fast (30 action seconds, 5 game minutes).</summary>
    public const int InstallTicks = 3000;

    /// <summary>Throwing the switch.</summary>
    public const int SwitchTicks = 300;
}
