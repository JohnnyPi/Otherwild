using Otherwild.Sim.World.Generation;
using Xunit;

namespace Otherwild.Sim.Tests;

/// <summary>
/// P4e: the room tables agree with the rooms the island builds. Every room a facility programme, a paddock's viewing
/// station or a transit station names is furnished by the loot table (<see cref="ItemPlan"/>) or listed as bare on purpose,
/// and no table (loot, security doors, motorised doors) names a room nothing builds any more.
/// </summary>
public class RoomTablesTests
{
    /// <summary>Every room name the island can build: the programmes, the viewing station, and what the golden islands built.</summary>
    private static readonly Lazy<IReadOnlySet<string>> Built = new(() =>
    {
        var names = new SortedSet<string>(StringComparer.Ordinal);
        foreach (FacilityProgram program in FacilityPrograms.Programs.Values)
            foreach (BuildingSpec building in program.Buildings)
                foreach (RoomSpec room in building.Rooms)
                    names.Add(room.Name);
        foreach (RoomSpec room in FacilityPrograms.ViewingStation.Rooms) names.Add(room.Name);
        foreach (string island in TestIslands.Cases.Keys)
            foreach (IndexedRoom room in RoomIndex.Build(TestIslands.World(island)).Rooms)
                names.Add(room.Name);
        return names;
    });

    private static bool AnyBuilt(string pattern) => Built.Value.Any(name => ItemPlan.Matches(pattern, name));

    /// <summary>The repo pack's loot tables (M1a: data, no longer a C# table).</summary>
    private static LootTable Loot => LootTable.For(TestContent.Registry);

    [Fact]
    public void EveryRoomTheIslandBuilds_IsFurnished_OrBareOnPurpose()
    {
        var neither = Built.Value.Where(name => !Loot.Furnishes(name) && !ItemPlan.BareRooms.Any(b => ItemPlan.Matches(b, name))).ToList();
        Assert.True(neither.Count == 0, "rooms with no loot rows that aren't listed as bare: " + string.Join(", ", neither));
        var both = Built.Value.Where(name => Loot.Furnishes(name) && ItemPlan.BareRooms.Any(b => ItemPlan.Matches(b, name))).ToList();
        Assert.True(both.Count == 0, "rooms listed as bare that the table furnishes: " + string.Join(", ", both));
    }

    [Fact]
    public void TheLootTable_NamesOnlyRoomsTheIslandBuilds()
    {
        var stale = Loot.Rooms.Concat(ItemPlan.BareRooms).Where(r => !AnyBuilt(r)).ToList();
        Assert.True(stale.Count == 0, "the loot table names rooms nothing builds: " + string.Join(", ", stale));
    }

    [Fact]
    public void TheDoorRules_NameOnlyRoomsTheIslandBuilds_AndLevelThreeIsSecure()
    {
        var stale = RoomRules.SecureRooms.Concat(RoomRules.MotorRooms).Where(r => !Built.Value.Contains(r)).Order(StringComparer.Ordinal).ToList();
        Assert.True(stale.Count == 0, "the door rules name rooms nothing builds: " + string.Join(", ", stale));
        Assert.Subset(RoomRules.SecureRooms.ToHashSet(), RoomRules.Level3Rooms.ToHashSet());
        Assert.Empty(RoomRules.SecureRooms.Intersect(RoomRules.MotorRooms));
    }

    [Theory]
    [InlineData("Seed vault", 3)]
    [InlineData("Plant genetics lab", 2)]
    [InlineData("Sound archive", 2)]
    [InlineData("Records", 3)]
    [InlineData("Growing house", 0)]
    public void TheNewSectorsRooms_HaveTheirKeycardLevels(string room, int level)
    {
        Assert.Equal(level, RoomRules.KeycardLevel(room));
    }

    [Fact]
    public void ThePressureLockHall_IsMotorised()
    {
        Assert.True(RoomRules.IsMotorised("Pressure-lock hall"));
        Assert.Equal(0, RoomRules.KeycardLevel("Pressure-lock hall"));
    }
}
