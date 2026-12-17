using Otherwild.Content;
using Otherwild.Sim.Actors;
using Otherwild.Sim.World.Generation;
using Xunit;

namespace Otherwild.Sim.Tests;

/// <summary>
/// M1a: the loot table moved from C# (<c>ItemPlan.Table</c>) into the default pack as <c>room_group</c> and <c>loot_table</c>
/// definitions. The old table is kept here, copied verbatim from beb0298, and the compiled data must match it row for row:
/// the same rooms in the same order, sites, chance, item spec, inside, condition and age. Rolls go by row number, so this
/// is what keeps every island's loot exactly as it was. Delete <see cref="LegacyLootTable"/> and this test once the data
/// has been edited on purpose.
/// </summary>
public class LootTableTests
{
    [Fact]
    public void TheDefaultPacksLootTables_AreTheOldCSharpTable_RowForRow()
    {
        LootTable table = LootTable.For(TestContent.Registry);
        Assert.Equal(LegacyLootTable.Table.Length, table.Rows.Count);
        for (int i = 0; i < table.Rows.Count; i++)
        {
            LegacyLootTable.Loot old = LegacyLootTable.Table[i];
            LootRow row = table.Rows[i];
            string at = $"row {i} ({row.Table}, {row.Spec.Kind})";
            Assert.True(string.Join("|", old.Rooms) == string.Join("|", row.Rooms), $"{at}: rooms {string.Join("|", row.Rooms)}, was {string.Join("|", old.Rooms)}");
            Assert.True(string.Join(",", old.Sites ?? []) == string.Join(",", row.Sites ?? []), $"{at}: sites");
            Assert.True(old.Percent == row.Percent, $"{at}: chance {row.Percent}, was {old.Percent}");
            ItemSpec expected = Assert.Single(TestContent.Catalog.ParseSpec(old.Spec.TrimStart('>'), "otherwild"));
            Assert.True(expected == row.Spec, $"{at}: spec {ItemCatalog.FormatSpec([row.Spec])}, was {ItemCatalog.FormatSpec([expected])}");
            Assert.True(old.Spec.StartsWith('>') == row.Inside, $"{at}: inside");
            Assert.True(old.Condition == row.Condition && old.Age == row.Age, $"{at}: condition and age");
        }
    }

    [Fact]
    public void TheDefaultPacksTables_RollInIdOrder_AfterTheirRoomGroups()
    {
        LootTable table = LootTable.For(TestContent.Registry);
        Assert.Equal(
            "otherwild:loot-010-rooms otherwild:loot-020-park-maps otherwild:loot-030-keycards otherwild:loot-040-source-tools " +
            "otherwild:loot-050-station-gear otherwild:loot-060-repair otherwild:loot-070-devices",
            string.Join(" ", table.Tables.Select(t => t.Value)));
        Assert.Same(table, LootTable.For(TestContent.Registry));
        Assert.Same(TestContent.Registry, TestContent.Catalog.Content);
    }
}

/// <summary>ItemPlan's loot table as C#, verbatim from beb0298 (before M1a), for <see cref="LootTableTests"/> only.</summary>
internal static class LegacyLootTable
{
    internal sealed record Loot(string[] Rooms, int Percent, string Spec, string[]? Sites = null)
    {
        public int? Condition { get; init; }

        public int? Age { get; init; }
    }

    // room names as the facility programmes, the paddocks' viewing stations and the transit stations give them (P4e: the
    // Crosswake Island programmes' rooms added, the old nuclear plant's and control centre's taken out)
    internal static readonly string[] Offices =
        ["Offices", "Lab offices", "Office", "Loading office", "Customs", "Harbourmaster's office", "Operations office", "Keeper's office", "Director's office"];
    internal static readonly string[] Lobbies = ["Lobby", "Security lobby", "Check-in", "Departure lounge", "Elevator lobby", "Cabin hall"];
    internal static readonly string[] Security = ["Security office"];
    internal static readonly string[] Armouries = ["Armoury"];
    internal static readonly string[] Workshops =
        ["Workshop", "Workshop floor", "Electrical bench", "Parts store", "Vehicle bays", "Hangar floor", "Boat bays", "Store", "Cargo hall", "Cargo room", "Packing floor", "Dive lockers"];
    internal static readonly string[] Plant =
        ["Backup generators", "Generator", "Generator room", "Switch room", "Turbine hall", "Steam separators", "Cooling plant", "UPS and batteries", "Battery room",
         "Pump room", "River intake pumps", "Compressor room", "Winch room"];
    internal static readonly string[] Kitchens = ["Kitchen", "Galley"];
    internal static readonly string[] Eating = ["Kitchen", "Galley", "Dining room", "Pantry", "Cold store"];
    internal static readonly string[] Sleeping = ["Bunk room*", "Quarters", "Bunks", "Guard room", "Common room"];
    internal static readonly string[] Washrooms = ["Washrooms", "Washroom", "Showers"];
    internal static readonly string[] Clinics = ["Veterinary room", "Decontamination"];
    internal static readonly string[] Labs =
        ["Sequencing lab", "Embryology lab", "Clean room", "Microscopy", "Fertilisation lab", "Wet lab", "Genetics lab", "Laboratory", "Specimen store", "Plant genetics lab"];
    internal static readonly string[] DataRooms = ["Server hall", "Network operations"];
    internal static readonly string[] Records = ["Records", "Sound archive"];
    internal static readonly string[] Control =
        ["Control room", "Radio room", "Tower cab", "Array control", "Radar room", "Observation room", "Instrument room", "Lookout", "Dispatch",
         "Controller room", "Recording booths", "Pressure-lock hall", "Keeper's room", "Viewing gallery"];
    internal static readonly string[] Lookouts = ["Lookout", "Tower cab", "Observation room", "Viewing gallery"];
    internal static readonly string[] Charts = ["Map room", "Chart room"];
    internal static readonly string[] Animals = ["Feed store", "Nursery pens", "Animal holding", "Incubation hall"];
    internal static readonly string[] Growing = ["Growing house", "Potting room"];

    /// <summary>The loot table, first guesses to tune. Rows are rolled in order, room by room.</summary>
    internal static readonly Loot[] Table =
    [
        // offices: a desk, and what people leave in desks
        new(Offices, 85, "desk"),
        new(Offices, 40, ">notebook"),
        new(Offices, 35, ">keycard level=1"),
        new(Offices, 15, ">security-log"),
        new(Offices, 15, ">painkillers"),
        new(Offices, 20, ">chocolate"),
        new(Offices, 15, ">flashlight"),
        new(["Director's office"], 50, ">keycard level=3"),
        new(["Director's office"], 60, ">research-file"),

        // front desks
        new(Lobbies, 50, "desk"),
        new(Lobbies, 60, ">keycard level=1"),
        new(Lobbies, 40, "fire-extinguisher"),

        // security: the duty desk, then the locked gun locker
        new(Security, 90, "desk"),
        new(Security, 60, ">keycard level=2"),
        new(Security, 70, ">security-log"),
        new(Security, 40, ">radio"),
        new(Security, 50, ">flashlight"),
        new(Security, 60, "locker locked level=2"),
        new(Security, 40, ">pistol"),
        new(Security, 40, ">magazine-9mm x2"),
        new(Security, 40, ">rounds-9mm x20"),
        new(Security, 30, ">taser"),

        // armouries: always a locker, locked at level 3
        new(Armouries, 100, "locker locked level=3"),
        new(Armouries, 50, ">shotgun"),
        new(Armouries, 60, ">shells-12 x12"),
        new(Armouries, 50, ">pistol"),
        new(Armouries, 50, ">magazine-9mm x2"),
        new(Armouries, 60, ">rounds-9mm x30"),
        new(Armouries, 30, ">rifle"),
        new(Armouries, 40, ">rounds-308 x10"),
        new(Armouries, 50, ">tactical-vest"),
        new(Armouries, 30, ">taser"),
        new(Armouries, 80, ">tranq-rifle", ["raptors"]),
        new(Armouries, 80, ">tranq-dart x6", ["raptors"]),

        // workshops and stores
        new(Workshops, 80, "cabinet"),
        new(Workshops, 50, ">tool-kit"),
        new(Workshops, 35, ">spare-parts"),
        new(Workshops, 50, ">duct-tape"),
        new(Workshops, 40, ">fuse x4"),
        new(Workshops, 30, ">multitool"),
        new(Workshops, 30, ">wire-cutters"),
        new(Workshops, 40, ">work-gloves"),
        new(Workshops, 20, ">bolt-cutters"),
        new(Workshops, 30, ">wire-spool"),
        new(Workshops, 40, "crate"),
        new(Workshops, 50, ">scrap-metal x2"),
        new(Workshops, 30, ">circuit-board x2"),
        new(Workshops, 25, "crowbar"),
        new(Workshops, 40, "jerry-can"),
        new(Workshops, 30, "lantern"),
        new(Workshops, 20, "stick x2"),
        new(Workshops, 25, "hard-hat"),

        // plant rooms
        new(Plant, 50, "jerry-can"),
        new(Plant, 25, "spare-parts"),
        new(Plant, 60, "fire-extinguisher"),
        new(Plant, 40, "cabinet"),
        new(Plant, 50, ">fuse x2"),
        new(Plant, 40, ">hard-hat"),
        new(Plant, 30, ">work-gloves"),
        new(Plant, 20, ">tool-kit"),

        // kitchens: the fridge, then the cupboards
        new(Kitchens, 80, "fridge"),
        new(Kitchens, 50, ">canned-food x2"),
        new(Kitchens, 40, ">soda x2"),
        new(Kitchens, 30, ">canned-peaches x2"),
        new(Eating, 60, "cabinet"),
        new(Eating, 50, ">noodles x3"),
        new(Eating, 50, ">crackers x2"),
        new(Eating, 30, ">dried-fruit"),
        new(Eating, 20, ">mre x2"),
        new(Eating, 40, "lighter"),
        new(Eating, 30, "matches"),
        new(Eating, 50, "fire-extinguisher"),
        new(Eating, 20, "thermos"),
        new(Eating, 30, "rag x3"),

        // where people slept: a locker each room
        new(Sleeping, 80, "locker"),
        new(Sleeping, 30, ">poncho"),
        new(Sleeping, 20, ">boots"),
        new(Sleeping, 30, ">energy-bar x2"),
        new(Sleeping, 25, ">flashlight"),
        new(Sleeping, 20, ">daypack"),
        new(Sleeping, 20, ">glow-stick x3"),
        new(Sleeping, 30, ">chocolate"),
        new(Sleeping, 25, ">soda"),
        new(Sleeping, 20, ">lighter"),
        new(Sleeping, 20, ">notebook"),
        new(Sleeping, 20, ">jerky x3"),
        new(Sleeping, 15, ">canteen"),
        new(Sleeping, 15, ">belt-pouch"),

        new(Washrooms, 70, "medicine-cabinet"),
        new(Washrooms, 40, ">bandage x2"),
        new(Washrooms, 30, ">painkillers"),
        new(Washrooms, 25, ">antiseptic"),

        // clinics
        new(Clinics, 90, "medicine-cabinet"),
        new(Clinics, 50, ">first-aid-kit"),
        new(Clinics, 40, ">suture-kit"),
        new(Clinics, 40, ">antibiotics"),
        new(Clinics, 50, ">antiseptic"),
        new(Clinics, 30, ">epi-pen"),
        new(Clinics, 30, ">burn-gel"),
        new(Clinics, 60, ">bandage x4"),
        new(Clinics, 50, "cabinet"),
        new(Clinics, 30, ">splint"),
        new(Clinics, 30, ">tourniquet x2"),
        new(Clinics, 30, ">water-tablets"),
        new(["Veterinary room"], 30, ">tranq-dart x2"),

        // labs: their files are locked away
        new(Labs, 60, "cabinet locked level=2"),
        new(Labs, 50, ">research-file"),
        new(Labs, 40, ">data-drive"),
        new(Labs, 50, "desk"),
        new(Labs, 40, ">notebook"),
        new(Labs, 20, ">battery-aa x2"),
        new(Labs, 40, "fire-extinguisher"),
        new(Labs, 20, "burn-gel"),

        new(DataRooms, 40, "data-drive"),
        new(DataRooms, 40, "circuit-board x2"),
        new(Records, 70, "cabinet"),
        new(Records, 60, ">research-file"),
        new(Records, 40, ">security-log"),
        new(Records, 30, ">data-drive"),

        // control rooms and lookouts
        new(Control, 70, "desk"),
        new(Control, 40, ">radio"),
        new(Control, 30, ">flashlight"),
        new(Control, 30, ">battery-aa x2"),
        new(Control, 30, ">keycard level=2"),
        new(Control, 30, "binoculars"),
        new(Lookouts, 70, "binoculars"),

        new(Charts, 80, "desk"),
        new(Charts, 60, ">compass"),
        new(Charts, 50, ">notebook"),

        // the Glass Orchard's growing houses and potting rooms
        new(Growing, 50, "cabinet"),
        new(Growing, 40, ">work-gloves"),
        new(Growing, 30, ">rag x3"),
        new(Growing, 40, "stick x2"),

        new(["Laundry"], 60, "cabinet"),
        new(["Laundry"], 40, ">poncho"),
        new(["Laundry"], 30, ">work-gloves"),
        new(["Laundry"], 60, ">rag x5"),
        new(["Laundry"], 20, ">boots"),

        new(Animals, 30, "rag x3"),
        new(Animals, 40, "stick x2"),
        new(Animals, 15, "tranq-dart x2"),

        new(["Cryo vault"], 20, "data-drive"),
        new(["Seed vault"], 70, "cabinet"),
        new(["Seed vault"], 50, ">research-file"),
        new(["Seed vault"], 30, ">data-drive"),

        // park maps (step 25b-2): common, but each charts only a tenth of its facility's area (the area a
        // station stands in), so charting an area takes several. A front office per kind of facility,
        // a second room per kind, and the transit stations
        new(["Lobby", "Security office"], 70, ">park-map", ["genetics"]),
        new(["Offices"], 70, ">park-map", ["court", "outstation", "orchard"]),
        new(["Harbourmaster's office"], 70, ">park-map", ["docks"]),
        new(["Operations office"], 70, ">park-map", ["airstrip"]),
        new(["Control room"], 70, ">park-map", ["geothermal"]),
        new(["Array control"], 70, ">park-map", ["weather"]),
        new(["Observation room"], 70, ">park-map", ["orgone"]),
        new(["Office"], 70, ">park-map", ["depot", "yard"]),
        new(["Map room"], 70, ">park-map", ["survey"]),
        new(["Radio room"], 70, ">park-map", ["comms"]),
        new(["Keeper's office"], 70, ">park-map", ["raptors"]),
        new(["Recording booths"], 70, ">park-map", ["choir"]),
        new(["Chart room"], 70, ">park-map", ["drowned"]),
        new(["Lab offices", "Director's office"], 50, ">park-map", ["genetics"]),
        new(["Map room", "Radio room"], 50, ">park-map", ["court"]),
        new(["Customs", "Loading office"], 50, ">park-map", ["docks"]),
        new(["Check-in", "Departure lounge"], 50, ">park-map", ["airstrip"]),
        new(["Workshop"], 50, ">park-map", ["geothermal"]),
        new(["Radar room"], 50, ">park-map", ["weather"]),
        new(["Laboratory"], 50, ">park-map", ["orgone"]),
        new(["Wet lab"], 50, ">park-map", ["outstation"]),
        new(["Dispatch"], 50, ">park-map", ["depot"]),
        new(["Instrument room"], 50, ">park-map", ["survey", "drowned"]),
        new(["Bunk room"], 50, ">park-map", ["comms"]),
        new(["Observation room"], 50, ">park-map", ["raptors"]),
        new(["Lookout"], 50, ">park-map", ["watch"]),
        new(["Potting room"], 50, ">park-map", ["orchard"]),
        new(["Controller room"], 50, ">park-map", ["yard"]),
        new(["Elevator lobby", "Cabin hall"], 80, ">park-map", ["transit"]),

        // keycards outside the doors they open (step 25b-2): every facility with secure rooms has a card
        // for its top level somewhere that isn't itself behind one of those doors
        new(["Offices"], 40, ">keycard level=2", ["outstation", "court"]),
        new(["Lab offices"], 35, ">keycard level=2", ["genetics"]),
        new(["Observation room"], 40, ">keycard level=3", ["orgone"]),
        new(["Keeper's office"], 40, ">keycard level=3", ["raptors"]),
        new(["Chart room"], 40, ">keycard level=3", ["drowned"]),
        new(["Offices"], 40, ">keycard level=3", ["orchard"]),
        new(["Recording booths"], 40, ">keycard level=2", ["choir"]),

        // the tools the resource sources need (P5a): now and then in any workshop, and nearly always at the coastal
        // service yard, the slice's own workshop; spearguns where divers and boats were kept. Last, so every row
        // before them rolls as it always has (a room's rolls go by row number).
        new(Workshops, 15, ">hatchet"),
        new(Workshops, 15, ">screwdriver-set"),
        new(["Store"], 85, "hatchet", ["yard"]),
        new(["Electrical bench"], 85, "screwdriver-set", ["yard"]),
        new(["Workshop floor"], 70, "knife", ["yard"]),
        new(["Dive lockers", "Boat bays"], 45, "speargun"),

        // what the station recipes need (P5b-2): a cooking pot in kitchens now and then and nearly always in the coastal
        // service yard's stores; the soldering iron on the yard's electrical bench, now and then in other workshops;
        // epoxy in the yard's parts store; the field shovel in workshops and the yard's stores. Last again, so every row
        // before them rolls as it always has.
        new(Kitchens, 30, "cooking-pot"),
        new(["Store"], 85, "cooking-pot", ["yard"]),
        new(["Electrical bench"], 85, "soldering-iron", ["yard"]),
        new(Workshops, 10, ">soldering-iron"),
        new(["Parts store"], 75, "epoxy-pack x2", ["yard"]),
        new(Workshops, 15, ">epoxy-pack"),
        new(Workshops, 12, ">field-shovel"),
        new(["Store"], 60, "field-shovel", ["yard"]),

        // condition and repair (P5c): the multimeter the radio's service needs, and the fixture's radio-01, a two-way
        // radio on the yard's electrical bench, ten years old and damaged (25)
        new(["Electrical bench"], 85, "multimeter", ["yard"]),
        new(Workshops, 10, ">multimeter"),
        new(["Electrical bench"], 100, "radio", ["yard"]) { Condition = 25, Age = 10 },

        // install and activate (P5d): the main pump's regulator, the one on the island and never made, locked away in a
        // cabinet in the yard's parts store (a yard keycard opens it, or a crowbar forces it). Last again.
        new(["Parts store"], 100, "cabinet locked level=1", ["yard"]),
        new(["Parts store"], 100, ">main-pump-regulator", ["yard"]),
    ];
}
