using System.Runtime.CompilerServices;
using Otherwild.Content;
using Otherwild.Sim.Actors;

namespace Otherwild.Sim.World.Generation;

/// <summary>
/// One row of the compiled loot table (M1a): in rooms with these names (a name ending '*' matches as a prefix), at
/// facilities of these kinds (any if null), this percent of the time, this item spec; <see cref="Inside"/> puts it in the
/// room's last container. <see cref="Table"/> is the loot table it came from.
/// </summary>
public sealed record LootRow(string Table, IReadOnlyList<string> Rooms, IReadOnlyList<string>? Sites, int Percent, ItemSpec Spec,
    bool Inside, int? Condition, int? Age)
{
    public bool Matches(string room, string siteKind) =>
        (Sites is null || Sites.Contains(siteKind)) && Rooms.Any(r => ItemPlan.Matches(r, room));
}

/// <summary>
/// Every loaded <c>loot_table</c> as one list of rows, in roll order (M1a): tables in the load order of the pack that owns
/// their namespace, then by ID, rows as written, with each row's room groups expanded to room names. A room's rolls go by
/// a row's place in this list (<see cref="ItemPlan"/>), so the default pack's tables, whose IDs sort in the order the old
/// C# table had, roll exactly as before. Built once per registry.
/// </summary>
public sealed class LootTable
{
    private static readonly ConditionalWeakTable<ContentRegistry, LootTable> Built = new();

    private LootTable(IReadOnlyList<LootRow> rows, IReadOnlyList<ContentId> tables)
    {
        Rows = rows;
        Tables = tables;
        Rooms = rows.SelectMany(row => row.Rooms).Distinct().ToList().AsReadOnly();
    }

    /// <summary>The rows, in roll order.</summary>
    public IReadOnlyList<LootRow> Rows { get; }

    /// <summary>The tables the rows came from, in roll order.</summary>
    public IReadOnlyList<ContentId> Tables { get; }

    /// <summary>Every room name the rows name (a name ending '*' is a prefix), in first-use order.</summary>
    public IReadOnlyList<string> Rooms { get; }

    /// <summary>Whether any row can roll in a room of this name (at a facility of some kind).</summary>
    public bool Furnishes(string room) => Rows.Any(row => row.Rooms.Any(r => ItemPlan.Matches(r, room)));

    /// <summary>The loot table of <paramref name="content"/>'s loot tables, compiled the first time it's asked for.</summary>
    public static LootTable For(ContentRegistry content)
    {
        ArgumentNullException.ThrowIfNull(content);
        return Built.GetValue(content, Build);
    }

    private static LootTable Build(ContentRegistry content)
    {
        var packAt = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < content.Packs.Count; i++)
            packAt.TryAdd(content.Packs[i].Id, i);
        var tables = content.All<LootTableDefinition>()
            .OrderBy(t => packAt.TryGetValue(t.Id.Namespace, out int at) ? at : int.MaxValue)
            .ThenBy(t => t.Id.Value, StringComparer.Ordinal)
            .ToList();
        var rows = new List<LootRow>();
        foreach (LootTableDefinition table in tables)
        {
            foreach (LootLine line in table.Rows)
            {
                var rooms = new List<string>();
                foreach (ContentId groupId in line.RoomGroups)
                    if (content.TryGet(groupId, out RoomGroupDefinition? group))
                        rooms.AddRange(group.Rooms);
                rooms.AddRange(line.RoomNames);
                var spec = new ItemSpec(line.Item, Count: line.Count, Level: line.Level, Locked: line.Locked);
                rows.Add(new LootRow(table.Id.Value, rooms.Distinct().ToList().AsReadOnly(), line.Sites.Count == 0 ? null : line.Sites,
                    line.Chance, spec, line.Inside, line.Condition, line.AgeYears));
            }
        }
        return new LootTable(rows.AsReadOnly(), tables.Select(t => t.Id).ToList().AsReadOnly());
    }
}
