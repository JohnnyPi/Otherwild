using Otherwild.Content;

namespace Otherwild.Sim.Tests.ContentLibrary;

/// <summary>The room_group and loot_table kinds (M1a): what a loot row may say, and what it may not.</summary>
public class LootSchemaTests
{
    const string Group = "schema: otherwild.content/v1\nkind: room_group\nid: workshops\nname: Workshops\nrooms: [\"Workshop\", \"Bunk room*\"]\n";

    static string Table(string rows) => "schema: otherwild.content/v1\nkind: loot_table\nid: loot-900\nname: Test loot\nrows:\n" + rows;

    static ContentLoadResult Load(string rows, string group = Group) =>
        TestPacks.LoadDefaultPack(TestPacks.Slice().With(("room-groups/workshops.yaml", group), ("loot/loot-900.yaml", Table(rows))));

    [Fact]
    public void ALootTable_Loads_WithEveryField_AndDefaults()
    {
        var result = Load(
            "  - {rooms: [workshops], room_names: [\"Store\"], sites: [yard, docks], chance: 85, item: ITM-CRF-004, count: 3, level: 2, locked: true, inside: true, condition: 25, age_years: 10}\n" +
            "  - {room_names: [\"Office\"], chance: 100, item: ITM-MAT-006}\n");
        TestPacks.AssertLoads(result);
        Assert.DoesNotContain(result.Diagnostics, d => d.Severity != ContentSeverity.Note);
        var table = result.Registry!.Get<LootTableDefinition>("otherwild:loot-900");
        Assert.Equal(ContentKinds.LootTable, table.Kind);
        Assert.Equal(2, table.Rows.Count);

        LootLine full = table.Rows[0];
        Assert.Equal("otherwild:workshops", Assert.Single(full.RoomGroups).Value);
        Assert.Equal("Store", Assert.Single(full.RoomNames));
        Assert.Equal("yard docks", string.Join(" ", full.Sites));
        Assert.Equal(85, full.Chance);
        Assert.Equal("otherwild:ITM-CRF-004", full.Item.Value);
        Assert.Equal(3, full.Count);
        Assert.Equal(2, full.Level);
        Assert.True(full.Locked);
        Assert.True(full.Inside);
        Assert.Equal(25, full.Condition);
        Assert.Equal(10, full.AgeYears);

        LootLine plain = table.Rows[1];
        Assert.Empty(plain.RoomGroups);
        Assert.Empty(plain.Sites);
        Assert.Equal(1, plain.Count);
        Assert.Equal(0, plain.Level);
        Assert.False(plain.Locked);
        Assert.False(plain.Inside);
        Assert.Null(plain.Condition);
        Assert.Null(plain.AgeYears);

        var group = result.Registry!.Get<RoomGroupDefinition>("otherwild:workshops");
        Assert.Equal(ContentKinds.RoomGroup, group.Kind);
        Assert.Equal("Workshop|Bunk room*", string.Join("|", group.Rooms));
    }

    [Theory]
    [InlineData("{chance: 50, item: ITM-CRF-004}", DiagnosticCodes.MissingField)]                                // no rooms at all
    [InlineData("{rooms: [workshops], chance: 50}", DiagnosticCodes.MissingField)]                                // no item
    [InlineData("{rooms: [workshops], item: ITM-CRF-004}", DiagnosticCodes.MissingField)]                         // no chance
    [InlineData("{rooms: [workshops], chance: 0, item: ITM-CRF-004}", DiagnosticCodes.BadValue)]
    [InlineData("{rooms: [workshops], chance: 101, item: ITM-CRF-004}", DiagnosticCodes.BadValue)]
    [InlineData("{rooms: [workshops], chance: 50, item: ITM-CRF-004, count: 0}", DiagnosticCodes.BadValue)]
    [InlineData("{rooms: [workshops], chance: 50, item: ITM-CRF-004, level: 4}", DiagnosticCodes.BadValue)]
    [InlineData("{rooms: [workshops], chance: 50, item: ITM-CRF-004, locked: yes}", DiagnosticCodes.BadValue)]
    [InlineData("{rooms: [workshops], chance: 50, item: ITM-CRF-004, condition: 101}", DiagnosticCodes.BadValue)]
    [InlineData("{room_names: [\"Bunk*room\"], chance: 50, item: ITM-CRF-004}", DiagnosticCodes.BadValue)]       // '*' only at the end
    [InlineData("{room_names: [\" Store\"], chance: 50, item: ITM-CRF-004}", DiagnosticCodes.BadValue)]
    [InlineData("{room_names: [\"Store\", \"Store\"], chance: 50, item: ITM-CRF-004}", DiagnosticCodes.BadValue)]
    [InlineData("{rooms: [workshops], sites: [Yard], chance: 50, item: ITM-CRF-004}", DiagnosticCodes.BadValue)]
    [InlineData("{rooms: [workshops], chance: 50, item: ITM-CRF-004, spec: \"desk x2\"}", DiagnosticCodes.UnknownField)]
    [InlineData("{rooms: [nowhere], chance: 50, item: ITM-CRF-004}", DiagnosticCodes.UnresolvedReference)]
    [InlineData("{rooms: [ITM-CRF-004], chance: 50, item: ITM-CRF-004}", DiagnosticCodes.WrongKind)]
    [InlineData("{rooms: [workshops], chance: 50, item: STN-HAND}", DiagnosticCodes.WrongKind)]
    [InlineData("{rooms: [workshops], chance: 50, item: ITM-NOPE-001}", DiagnosticCodes.UnresolvedReference)]
    public void BadLootRows_AreErrors(string row, string code)
    {
        TestPacks.AssertError(Load("  - " + row + "\n"), code);
    }

    [Fact]
    public void ALootTable_NeedsRows_AndARoomGroup_NeedsRooms()
    {
        TestPacks.AssertError(TestPacks.LoadDefaultPack(TestPacks.Slice().With(("loot/loot-900.yaml", Table("")))), DiagnosticCodes.MissingField);
        TestPacks.AssertError(Load("  - {rooms: [workshops], chance: 50, item: ITM-CRF-004}\n",
            "schema: otherwild.content/v1\nkind: room_group\nid: workshops\nname: Workshops\nrooms: []\n"), DiagnosticCodes.MissingField);
    }

    [Fact]
    public void TheFingerprint_SeesEveryLootField()
    {
        const string row = "  - {rooms: [workshops], chance: 50, item: ITM-CRF-004, inside: true}\n";
        string baseline = Load(row).Registry!.Fingerprint;
        Assert.Equal(baseline, Load("  - {item: ITM-CRF-004, chance: 50, inside: true, rooms: [workshops]}\n").Registry!.Fingerprint);
        foreach (string changed in new[]
        {
            "  - {rooms: [workshops], chance: 51, item: ITM-CRF-004, inside: true}\n",
            "  - {rooms: [workshops], chance: 50, item: ITM-MAT-006, inside: true}\n",
            "  - {rooms: [workshops], chance: 50, item: ITM-CRF-004}\n",
            "  - {rooms: [workshops], chance: 50, item: ITM-CRF-004, inside: true, count: 2}\n",
            "  - {rooms: [workshops], chance: 50, item: ITM-CRF-004, inside: true, condition: 50}\n",
            "  - {rooms: [workshops], room_names: [\"Store\"], chance: 50, item: ITM-CRF-004, inside: true}\n",
        })
            Assert.NotEqual(baseline, Load(changed).Registry!.Fingerprint);
    }
}
