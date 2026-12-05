#nullable enable
namespace Otherwild.Content;

/// <summary>
/// One row of a loot table (M1a): in rooms of these groups or names, at facilities of these kinds (any if none), this
/// percent of the time, this many of this item. <see cref="Inside"/> puts it in the room's last container (on the floor
/// if there's none); <see cref="Locked"/> locks a container, at <see cref="Level"/> (a keycard's level too).
/// <see cref="Condition"/> and <see cref="AgeYears"/> fix what its age would otherwise give.
/// </summary>
public sealed record LootLine(
    IReadOnlyList<ContentId> RoomGroups,
    IReadOnlyList<string> RoomNames,
    IReadOnlyList<string> Sites,
    int Chance,
    ContentId Item,
    int Count,
    int Level,
    bool Locked,
    bool Inside,
    int? Condition,
    int? AgeYears);

/// <summary>
/// <c>kind: loot_table</c> (M1a). What rooms hold, rolled row by row when an island's loot is laid out. Every loaded
/// table is rolled: the packs' tables in load order (a table goes where the pack that owns its namespace loads), each
/// pack's by ID, rows in the order written. A room's rolls go by a row's place in that list, so a table that changes its
/// row count moves the rolls of the tables after it. A mod adds loot with a table of its own, or overrides one of the
/// default pack's tables by its full ID.
/// </summary>
public sealed record LootTableDefinition : ContentDefinition
{
    public override string Kind => ContentKinds.LootTable;

    public IReadOnlyList<LootLine> Rows { get; init; } = [];

    internal override void WriteFields(CanonicalWriter w)
    {
        w.Text("rows");
        w.Count(Rows.Count);
        foreach (LootLine row in Rows)
        {
            w.Field("rooms", row.RoomGroups.Select(g => g.Value).ToList());
            w.Field("room_names", row.RoomNames);
            w.SetField("sites", row.Sites);
            w.Field("chance", row.Chance);
            w.Field("item", row.Item);
            w.Field("count", row.Count);
            w.Field("level", row.Level);
            w.Field("locked", row.Locked);
            w.Field("inside", row.Inside);
            w.Text("condition");
            if (row.Condition is int condition)
                w.Number(condition);
            else
                w.Nothing();
            w.Text("age_years");
            if (row.AgeYears is int age)
                w.Number(age);
            else
                w.Nothing();
        }
    }
}
