using Otherwild.Sim.Actors;
using Otherwild.Sim.Core;
using Otherwild.Sim.ContentIntegration;

namespace Otherwild.Sim.World.Generation;

/// <summary>
/// The island's loot for one run, built before any actor exists (see Simulation.UseItems), without
/// changing a tile: each room the facility programmes name gets what such a room would hold, rolled
/// row by row from a table, on its free floor (inside the walls, off the furniture, clear of the
/// doors). Fixtures (lockers, desks, fridges, cabinets) stand against the walls and what's rolled for
/// "inside" goes into the last one placed in the room. Locks and keycards belong to their facility:
/// their tag is its name, and a card opens locks of its level and below. The monorail key lies in
/// its objective's room. The same world and run seed always give the same items, ids and all.
/// </summary>
public static class ItemPlan
{
    /// <summary>
    /// One row of the loot table: in rooms with these names (a name ending '*' matches as a prefix),
    /// at facilities of these kinds (any if null), this percent of the time, these items. A spec
    /// starting '>' goes inside the room's last container (on the floor if it has none). The table is the default
    /// pack's, so its IDs are bare, as in the pack's own YAML (P11 moves it there).
    /// </summary>
    private sealed record Loot(string[] Rooms, int Percent, string Spec, string[]? Sites = null)
    {
        public bool Inside { get; } = Spec.StartsWith('>');

        /// <summary>A fixed condition (0–100) for what this row places, instead of what its age would give (P5c).</summary>
        public int? Condition { get; init; }

        /// <summary>A fixed age in years for what this row places (P5c).</summary>
        public int? Age { get; init; }


        public bool Matches(string room, string siteKind) =>
            (Sites is null || Sites.Contains(siteKind))
            && Rooms.Any(r => ItemPlan.Matches(r, room));
    }

    // room names as the facility programmes, the paddocks' viewing stations and the transit stations give them (P4e: the
    // Crosswake Island programmes' rooms added, the old nuclear plant's and control centre's taken out)
    private static readonly string[] Offices =
        ["Offices", "Lab offices", "Office", "Loading office", "Customs", "Harbourmaster's office", "Operations office", "Keeper's office", "Director's office"];
    private static readonly string[] Lobbies = ["Lobby", "Security lobby", "Check-in", "Departure lounge", "Elevator lobby", "Cabin hall"];
    private static readonly string[] Security = ["Security office"];
    private static readonly string[] Armouries = ["Armoury"];
    private static readonly string[] Workshops =
        ["Workshop", "Workshop floor", "Electrical bench", "Parts store", "Vehicle bays", "Hangar floor", "Boat bays", "Store", "Cargo hall", "Cargo room", "Packing floor", "Dive lockers"];
    private static readonly string[] Plant =
        ["Backup generators", "Generator", "Generator room", "Switch room", "Turbine hall", "Steam separators", "Cooling plant", "UPS and batteries", "Battery room",
         "Pump room", "River intake pumps", "Compressor room", "Winch room"];
    private static readonly string[] Kitchens = ["Kitchen", "Galley"];
    private static readonly string[] Eating = ["Kitchen", "Galley", "Dining room", "Pantry", "Cold store"];
    private static readonly string[] Sleeping = ["Bunk room*", "Quarters", "Bunks", "Guard room", "Common room"];
    private static readonly string[] Washrooms = ["Washrooms", "Washroom", "Showers"];
    private static readonly string[] Clinics = ["Veterinary room", "Decontamination"];
    private static readonly string[] Labs =
        ["Sequencing lab", "Embryology lab", "Clean room", "Microscopy", "Fertilisation lab", "Wet lab", "Genetics lab", "Laboratory", "Specimen store", "Plant genetics lab"];
    private static readonly string[] DataRooms = ["Server hall", "Network operations"];
    private static readonly string[] Records = ["Records", "Sound archive"];
    private static readonly string[] Control =
        ["Control room", "Radio room", "Tower cab", "Array control", "Radar room", "Observation room", "Instrument room", "Lookout", "Dispatch",
         "Controller room", "Recording booths", "Pressure-lock hall", "Keeper's room", "Viewing gallery"];
    private static readonly string[] Lookouts = ["Lookout", "Tower cab", "Observation room", "Viewing gallery"];
    private static readonly string[] Charts = ["Map room", "Chart room"];
    private static readonly string[] Animals = ["Feed store", "Nursery pens", "Animal holding", "Incubation hall"];
    private static readonly string[] Growing = ["Growing house", "Potting room"];

    /// <summary>
    /// Rooms that get nothing from the table on purpose: halls and passages, pens and cells, and rooms whose contents wait for
    /// their phase (the Choir's resonance chamber for P13's anomalies). Every other room a programme names has a row (P4e's test).
    /// </summary>
    public static readonly IReadOnlyList<string> BareRooms =
        ["Airlock", "Elevator", "Stair hall", "Squeeze chute", "Holding cell*", "Liquid nitrogen store", "Accumulator chamber", "Resonance chamber"];

    /// <summary>The loot table, first guesses to tune. Rows are rolled in order, room by room.</summary>
    private static readonly Loot[] Table =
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
        new(Workshops, 15, ">ITM-TOL-012"),
        new(Workshops, 15, ">ITM-TOL-003"),
        new(["Store"], 85, "ITM-TOL-012", ["yard"]),
        new(["Electrical bench"], 85, "ITM-TOL-003", ["yard"]),
        new(["Workshop floor"], 70, "knife", ["yard"]),
        new(["Dive lockers", "Boat bays"], 45, "ITM-RNG-006"),

        // what the station recipes need (P5b-2): a cooking pot in kitchens now and then and nearly always in the coastal
        // service yard's stores; the soldering iron on the yard's electrical bench, now and then in other workshops;
        // epoxy in the yard's parts store; the field shovel in workshops and the yard's stores. Last again, so every row
        // before them rolls as it always has.
        new(Kitchens, 30, "ITM-SUR-005"),
        new(["Store"], 85, "ITM-SUR-005", ["yard"]),
        new(["Electrical bench"], 85, "ITM-TOL-008", ["yard"]),
        new(Workshops, 10, ">ITM-TOL-008"),
        new(["Parts store"], 75, "ITM-MAT-007 x2", ["yard"]),
        new(Workshops, 15, ">ITM-MAT-007"),
        new(Workshops, 12, ">ITM-TOL-011"),
        new(["Store"], 60, "ITM-TOL-011", ["yard"]),

        // condition and repair (P5c): the multimeter the radio's service needs, and the fixture's radio-01, a two-way
        // radio on the yard's electrical bench, ten years old and damaged (25)
        new(["Electrical bench"], 85, "ITM-TOL-009", ["yard"]),
        new(Workshops, 10, ">ITM-TOL-009"),
        new(["Electrical bench"], 100, "radio", ["yard"]) { Condition = 25, Age = 10 },

        // install and activate (P5d): the main pump's regulator, the one on the island and never made, locked away in a
        // cabinet in the yard's parts store (a yard keycard opens it, or a crowbar forces it). Last again.
        new(["Parts store"], 100, "cabinet locked level=1", ["yard"]),
        new(["Parts store"], 100, ">ITM-ADM-001", ["yard"]),
    ];

    /// <summary>Every room name the table names (a name ending '*' is a prefix), in first-use order, for the table's tests.</summary>
    public static IReadOnlyList<string> TableRooms { get; } = Table.SelectMany(row => row.Rooms).Distinct().ToList();

    /// <summary>Whether any row of the table can roll in a room of this name (at a facility of some kind).</summary>
    public static bool Furnishes(string room) => Table.Any(row => row.Rooms.Any(r => Matches(r, room)));

    /// <summary>Whether a room name matches one of the table's names, '*' ending a prefix.</summary>
    public static bool Matches(string pattern, string room) =>
        pattern.EndsWith('*') ? room.StartsWith(pattern[..^1], StringComparison.Ordinal) : pattern == room;

    /// <summary>The table's specs read with a session's catalog, once per catalog (row by row, as <see cref="Table"/>).</summary>
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ItemCatalog, IReadOnlyList<ItemSpec>[]> Parsed = new();

    private static IReadOnlyList<ItemSpec>[] TableFor(ItemCatalog items) =>
        Parsed.GetValue(items, catalog => Table.Select(row => catalog.ParseSpec(row.Spec.TrimStart('>'), "otherwild")).ToArray());

    /// <summary>A building of this many rooms or more keeps a fire extinguisher by its first room's door, most of the time.</summary>
    private const int ExtinguisherRooms = 4, ExtinguisherPercent = 70;

    /// <summary>The run's loot as a ledger of items lying on the island, ready for Simulation.UseItems: pass the simulation's catalog.</summary>
    public static ItemLedger Build(IslandWorld world, ulong runSeed, ItemCatalog items)
    {
        IslandWorks works = world.Works;
        ulong seed = new StateHasher().Add((ulong)world.Params.Seed).Add("loot").Add(runSeed).Value;
        var ledger = new ItemLedger(items);
        var table = TableFor(items);
        var siteKinds = new Dictionary<string, string>();
        var siteIndex = new Dictionary<string, int>();
        for (int i = 0; i < works.Sites.Count; i++)
        {
            siteKinds.TryAdd(works.Sites[i].Name, works.Sites[i].Kind);
            siteIndex.TryAdd(works.Sites[i].Name, i);
        }
        FacilityAreas areas = world.Areas();
        var mapsIn = new Dictionary<int, int>(); // park maps placed so far in each area

        // the furniture of each room, by the room's label
        var furniture = new Dictionary<int, List<Prim>>();
        foreach (Prim p in works.Prims.InOrder())
        {
            if (p.Kind != PrimKind.Furniture)
                continue;
            if (!furniture.TryGetValue(p.Label, out var list))
                furniture[p.Label] = list = new List<Prim>();
            list.Add(p);
        }
        Objective? key = works.Objectives.FirstOrDefault(o => o.Key == "monorail-key");
        // the state each sector's sites are in: how long their gear has lain (P5c); ADM's own sites have none
        var stateOf = works.Program.States.ToDictionary(st => st.Sector, st => st.State, StringComparer.Ordinal);

        foreach (Prim building in works.Prims.InOrder())
        {
            if (building.Kind != PrimKind.Building || building.Rooms is not { Count: > 0 } rooms)
                continue;
            var doors = building.Doors ?? new List<(int X, int Y)>();
            for (int index = 0; index < rooms.Count; index++)
            {
                Room room = rooms[index];
                string label = works.Labels[room.Label];
                string[] parts = label.Split(" · ");
                string site = parts[0], name = parts[^1];
                string kind = siteKinds.TryGetValue(site, out string? k) ? k : "transit";
                string? state = siteIndex.TryGetValue(site, out int at) && works.Sites[at].Sector is { } sector
                    && stateOf.TryGetValue(sector, out string? seeded) ? seeded : null;
                var floor = new Floor(FreeTiles(room, furniture.TryGetValue(room.Label, out var stuff) ? stuff : null, doors), seed, label);
                if (floor.IsEmpty)
                    continue;
                // the area a park map found here charts: its facility's, or the one a station stands in
                int area = siteIndex.TryGetValue(site, out int si) ? si : areas.AreaAt((room.X0 + room.X1) / 2.0, (room.Y0 + room.Y1) / 2.0);

                Item? container = null;
                for (int row = 0; row < Table.Length; row++)
                {
                    Loot loot = Table[row];
                    if (!loot.Matches(name, kind) || Roll(seed, label, row) >= loot.Percent)
                        continue;
                    foreach (ItemSpec spec in table[row])
                    {
                        foreach (Item item in Make(ledger, spec, site, seed, label, row))
                        {
                            Age(item, seed, state, loot.Condition, loot.Age);
                            if (item.Def.Has(ItemHandlers.ParkMap) && area >= 0 && areas.SheetOrder(area) is { Count: > 0 } order)
                            {
                                int nth = mapsIn.GetValueOrDefault(area);
                                mapsIn[area] = nth + 1;
                                item.Tag = ParkMaps.Tag(works.Sites[area], order[nth % order.Count]);
                            }
                            if (loot.Inside && container is not null && container.RefusesToHold(item) is null)
                            {
                                container.Insert(item);
                                continue;
                            }
                            var (x, y) = floor.Take(againstWall: item.Def.Is(ItemCategory.Fixture) || item.IsContainer && item.Def.Size == ItemSize.TwoHanded);
                            ledger.Lay(item, x, y, onDeck: false);
                            if (item.Def.Holds is { Only: null } && !loot.Inside)
                                container = item;
                        }
                    }
                }

                if (index == 0 && rooms.Count >= ExtinguisherRooms && Roll(seed, label, -1) < ExtinguisherPercent)
                {
                    var (x, y) = floor.Take(againstWall: true);
                    Item extinguisher = ledger.Create(OtherwildItems.FireExtinguisher);
                    Age(extinguisher, seed, state, null, null);
                    ledger.Lay(extinguisher, x, y, onDeck: false);
                }

                if (key is not null && key.Site == site && label == $"{key.Site} · {key.Room}")
                {
                    var (x, y) = floor.Take(againstWall: false);
                    ledger.Lay(ledger.Create(OtherwildItems.Keycard, tag: "monorail", level: 1), x, y, onDeck: false);
                    key = null; // one key
                }
            }
        }
        return ledger;
    }

    /// <summary>
    /// Ages found gear (P5c): each piece with a condition gets years by its facility's state
    /// (<see cref="ConditionRules.AgeRange"/>), loses its kind's ageing for each, give or take five points, and from 25
    /// down may be broken already. Rolled on its own hash of the item's ID, so the rows' rolls are untouched. A row may
    /// fix the condition and age instead.
    /// </summary>
    private static void Age(Item item, ulong seed, string? state, int? condition, int? age)
    {
        foreach (Item part in item.SelfAndNested())
        {
            if (part.Def.Condition is not { } spec)
                continue;
            ulong h = new StateHasher().Add(seed).Add("condition").Add(part.Id).Value;
            var (min, max) = ConditionRules.AgeRange(state);
            int years = age ?? min + (int)(h % (ulong)(max - min + 1));
            int jitter = (int)((h >> 16) % 101) - 50;
            part.AgeYears = years;
            part.ConditionTenths = condition is int fixedAt ? fixedAt * 10 : ConditionRules.AgedTenths(spec.AgeingPerYear, years, jitter);
            if (condition is null)
                part.Broken = (int)((h >> 32) % 100) < ConditionRules.FoundBrokenPercent(part.Condition);
        }
    }

    /// <summary>A roll of 0–99 for one row of one room.</summary>
    private static int Roll(ulong seed, string label, int row) =>
        (int)(new StateHasher().Add(seed).Add(label).Add(row).Value % 100);

    /// <summary>
    /// The items one spec makes for a room: locks and keycards tagged with the facility; fills (water,
    /// fuel, a lighter's uses, batteries' charge) somewhere between a fifth and full; guns and
    /// magazines empty unless the spec says.
    /// </summary>
    private static IEnumerable<Item> Make(ItemLedger ledger, ItemSpec spec, string site, ulong seed, string label, int row)
    {
        var def = ledger.Catalog.Of(spec.Kind);
        int copies = def.Stacks ? 1 : spec.Count;
        for (int i = 0; i < copies; i++)
        {
            bool keyed = def.Is(ItemCategory.Key) || spec.Locked;
            var item = ledger.Create(spec.Kind, def.Stacks ? spec.Count : spec.Amount, keyed ? spec.Tag ?? site : spec.Tag, spec.Level,
                fitted: !spec.Empty);
            item.Locked = spec.Locked && def.Holds is { Closes: true };
            int n = 0;
            foreach (Item part in item.SelfAndNested())
            {
                var partDef = part.Def;
                if (spec.Amount is null && !partDef.Stacks && partDef.Unit is not null && partDef.Fills is null && partDef.StartAmount > 0)
                {
                    int percent = 20 + (int)(new StateHasher().Add(seed).Add(label).Add(row).Add(i).Add(n++).Add("fill").Value % 81);
                    part.Amount = Math.Max(1, partDef.MaxAmount * percent / 100);
                }
            }
            yield return item;
        }
    }

    /// <summary>
    /// A room's free floor: inside its walls, off its furniture, and not just inside a door (so
    /// nothing stands in a doorway). Island metres, row by row.
    /// </summary>
    internal static List<(int X, int Y)> FreeTiles(Room room, List<Prim>? furniture, List<(int X, int Y)> doors)
    {
        var free = new List<(int X, int Y)>();
        for (int y = room.Y0 + 1; y <= room.Y1 - 1; y++)
        {
            for (int x = room.X0 + 1; x <= room.X1 - 1; x++)
            {
                if (furniture is not null && furniture.Any(f => x >= f.X0 && x <= f.X1 && y >= f.Y0 && y <= f.Y1))
                    continue;
                if (doors.Any(d => Math.Abs(d.X - x) + Math.Abs(d.Y - y) <= 1))
                    continue;
                free.Add((x, y));
            }
        }
        return free;
    }

    /// <summary>A room's free floor, handed out a tile at a time, by the seed: things against the walls first if asked.</summary>
    private sealed class Floor
    {
        private readonly List<(int X, int Y)> _all;
        private readonly List<(int X, int Y)> _left;
        private readonly ulong _seed;
        private readonly string _label;
        private readonly int _x0, _x1, _y0, _y1;
        private int _taken;

        public Floor(List<(int X, int Y)> tiles, ulong seed, string label)
        {
            _all = tiles;
            _left = new List<(int X, int Y)>(tiles);
            _seed = seed;
            _label = label;
            if (tiles.Count > 0)
            {
                _x0 = tiles.Min(t => t.X);
                _x1 = tiles.Max(t => t.X);
                _y0 = tiles.Min(t => t.Y);
                _y1 = tiles.Max(t => t.Y);
            }
        }

        public bool IsEmpty => _all.Count == 0;

        /// <summary>A free tile (against a wall if asked and there is one), taken so the next thing goes elsewhere; when none are left, any of the room's.</summary>
        public (int X, int Y) Take(bool againstWall)
        {
            var pool = _left.Count > 0 ? _left : _all;
            var choice = againstWall ? pool.Where(t => t.X == _x0 || t.X == _x1 || t.Y == _y0 || t.Y == _y1).ToList() : pool;
            if (choice.Count == 0)
                choice = pool;
            var tile = choice[(int)(new StateHasher().Add(_seed).Add(_label).Add("tile").Add(_taken++).Value % (ulong)choice.Count)];
            _left.Remove(tile);
            return tile;
        }
    }
}
