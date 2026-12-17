using Otherwild.Content;

namespace Otherwild.Sim.World.Generation;

/// <summary>
/// Where the island's devices stand (P5d): each in the rooms of a name at facilities of a kind, placed by the island
/// alone, so the same seed always gives the same devices with the same <c>WorldInstanceId</c>s. For now the one is the
/// main pump's power controller, in the coastal service yard's pump house. A C# table, like <see cref="SourcePlan"/>'s,
/// until devices are placed by content (P11). Like the other plans it changes no tile, so the golden hashes and the
/// island lab don't see it.
/// </summary>
public static class DevicePlan
{
    /// <summary>
    /// One placement: a device kind, its key, the room it stands in, at facilities of this kind, and the room whose tap
    /// it runs. The key names the devices' <c>WorldInstanceId</c>s: the catalog code the kind had before step 2.5, so
    /// the rename changed no instance ID in a save.
    /// </summary>
    private sealed record Placement(string Local, string Key, string Room, string SiteKind, string? TapRoom);

    private static readonly Placement[] Table =
    [
        new("main-pump-power-controller", "DEV-ADM-001", "Controller room", "yard", "Pump room"),
    ];

    /// <summary>The pack the table's kinds come from (P11 moves the table into it).</summary>
    public const string Pack = "otherwild";

    /// <summary>
    /// The island's devices, from the kinds the content has (a kind the packs don't define isn't placed), in table order
    /// and then room order. The same island always gives the same list.
    /// </summary>
    public static IReadOnlyList<WorldDevice> Build(IslandWorld world, RoomIndex rooms, ContentRegistry content)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(rooms);
        ArgumentNullException.ThrowIfNull(content);
        var devices = new List<WorldDevice>();
        foreach (Placement p in Table)
        {
            if (!content.TryGet(new ContentId($"{Pack}:{p.Local}"), out DeviceDefinition? kind))
                continue;
            int slot = 0;
            foreach (IndexedRoom room in rooms.Rooms)
            {
                if (room.Name != p.Room || room.Kind != p.SiteKind)
                    continue;
                IndexedRoom? tap = p.TapRoom is null
                    ? null
                    : rooms.Rooms.FirstOrDefault(r => r.SiteIndex == room.SiteIndex && r.Building == room.Building && r.Name == p.TapRoom);
                devices.Add(new WorldDevice(devices.Count, IslandGen.InstanceId(world.Params.Seed, $"device.{p.Key}:{slot}"), kind, room, tap));
                slot++;
            }
        }
        return devices;
    }
}
