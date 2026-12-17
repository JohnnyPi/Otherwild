using Otherwild.Sim.Actors;
using Otherwild.Sim.Core;
using Otherwild.Sim.ContentIntegration;

namespace Otherwild.Sim.World.Generation;

/// <summary>
/// The island's loot for one run, built before any actor exists (see Simulation.UseItems), without
/// changing a tile: each room the facility programmes name gets what such a room would hold, rolled
/// row by row from the content's loot tables (<see cref="LootTable"/>; since M1a they're the packs'
/// <c>loot_table</c> definitions, no longer a C# table), on its free floor (inside the walls, off the furniture, clear of the
/// doors). Fixtures (lockers, desks, fridges, cabinets) stand against the walls and what's rolled for
/// "inside" goes into the last one placed in the room. Locks and keycards belong to their facility:
/// their tag is its name, and a card opens locks of its level and below. The monorail key lies in
/// its objective's room. The same world and run seed always give the same items, ids and all.
/// </summary>
public static class ItemPlan
{
    /// <summary>
    /// Rooms that get nothing from the loot tables on purpose: halls and passages, pens and cells, and rooms whose contents wait for
    /// their phase (the Choir's resonance chamber for P13's anomalies). Every other room a programme names has a row (P4e's test).
    /// Still C# until the facility programmes are data (M2).
    /// </summary>
    public static readonly IReadOnlyList<string> BareRooms =
        ["Airlock", "Elevator", "Stair hall", "Squeeze chute", "Holding cell*", "Liquid nitrogen store", "Accumulator chamber", "Resonance chamber"];

    /// <summary>Whether a room name matches one of the table's names, '*' ending a prefix.</summary>
    public static bool Matches(string pattern, string room) =>
        pattern.EndsWith('*') ? room.StartsWith(pattern[..^1], StringComparison.Ordinal) : pattern == room;

    /// <summary>A building of this many rooms or more keeps a fire extinguisher by its first room's door, most of the time.</summary>
    private const int ExtinguisherRooms = 4, ExtinguisherPercent = 70;

    /// <summary>The run's loot as a ledger of items lying on the island, ready for Simulation.UseItems: pass the simulation's catalog.</summary>
    public static ItemLedger Build(IslandWorld world, ulong runSeed, ItemCatalog items)
    {
        IslandWorks works = world.Works;
        ulong seed = new StateHasher().Add((ulong)world.Params.Seed).Add("loot").Add(runSeed).Value;
        var ledger = new ItemLedger(items);
        LootTable loot = LootTable.For(items.Content);
        var siteKinds = new Dictionary<string, string>();
        var siteIndex = new Dictionary<string, int>();
        for (int i = 0; i < works.Sites.Count; i++)
        {
            siteKinds.TryAdd(works.Sites[i].Name, works.Sites[i].Kind);
            siteIndex.TryAdd(works.Sites[i].Name, i);
        }
        // a paddock's viewing station is the paddock's, as the room index has it (A32); every other room outside a
        // facility is a lift's or monorail station's
        foreach (Paddock paddock in works.Paddocks)
            siteKinds.TryAdd(paddock.Name, FacilityPrograms.PaddockKind);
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
                string kind = siteKinds.TryGetValue(site, out string? k) ? k : FacilityPrograms.TransitKind;
                string? state = siteIndex.TryGetValue(site, out int at) && works.Sites[at].Sector is { } sector
                    && stateOf.TryGetValue(sector, out string? seeded) ? seeded : null;
                var floor = new Floor(FreeTiles(room, furniture.TryGetValue(room.Label, out var stuff) ? stuff : null, doors), seed, label);
                if (floor.IsEmpty)
                    continue;
                // the area a park map found here charts: its facility's, or the one a station stands in
                int area = siteIndex.TryGetValue(site, out int si) ? si : areas.AreaAt((room.X0 + room.X1) / 2.0, (room.Y0 + room.Y1) / 2.0);

                Item? container = null;
                for (int row = 0; row < loot.Rows.Count; row++)
                {
                    LootRow entry = loot.Rows[row];
                    if (!entry.Matches(name, kind) || Roll(seed, label, row) >= entry.Percent)
                        continue;
                    foreach (Item item in Make(ledger, entry.Spec, site, seed, label, row))
                    {
                        Age(item, seed, state, entry.Condition, entry.Age);
                        if (item.Def.Has(ItemHandlers.ParkMap) && area >= 0 && areas.SheetOrder(area) is { Count: > 0 } order)
                        {
                            int nth = mapsIn.GetValueOrDefault(area);
                            mapsIn[area] = nth + 1;
                            item.Tag = ParkMaps.Tag(works.Sites[area], order[nth % order.Count]);
                        }
                        if (entry.Inside && container is not null && container.RefusesToHold(item) is null)
                        {
                            container.Insert(item);
                            continue;
                        }
                        var (x, y) = floor.Take(againstWall: item.Def.Is(ItemCategory.Fixture) || item.IsContainer && item.Def.Size == ItemSize.TwoHanded);
                        ledger.Lay(item, x, y, onDeck: false);
                        if (item.Def.Holds is { Only: null } && !entry.Inside)
                            container = item;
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
