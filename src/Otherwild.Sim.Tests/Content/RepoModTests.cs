using Otherwild.Content;
using Otherwild.Sim.Actors;
using Otherwild.Sim.ContentIntegration;
using Otherwild.Sim.World.Generation;

namespace Otherwild.Sim.Tests.ContentLibrary;

/// <summary>
/// The repo's example mods in content/mods (M0), loaded the way the game loads a mod set: on top of content/packs, with the
/// default pack required and every item runtime-ready. The default load order must give exactly the registry the game had
/// before mods existed.
/// </summary>
public class RepoModTests
{
    static readonly string Mods = Path.Combine(RepoContent.Root, "content", "mods");

    static PackFolder[] Folders() => new[]
    {
        new PackFolder("built-in", new FileSystemContentSource(RepoContent.Packs), BuiltIn: true),
        new PackFolder("mods", new FileSystemContentSource(Mods)),
    };

    static ModLoadReport Load(params string[] order) => SimContent.LoadModSet(Folders(), new LoadOrder(order));

    static int FiberMass(ModLoadReport report) => report.Registry!.Get<ItemDefinition>("otherwild:ITM-CRF-004").MassG;

    [Fact]
    public void TheDefaultLoadOrder_IsTheGameAsItWas()
    {
        ModLoadReport report = SimContent.LoadModSet(Folders(), SimContent.DefaultOrder);
        Assert.True(report.Succeeded, ModReportText.Write(report));
        Assert.Equal(RepoContent.Registry.Fingerprint, report.Fingerprint);
        Assert.Equal("otherwild", report.Loaded.ToString());
        Assert.Empty(report.Overrides);
        // The examples are installed, not enabled.
        foreach (string id in new[] { "example-cordage", "example-hardship", "example-broken" })
            Assert.Equal(PackStatus.Disabled, report.Find(id)?.Status);
    }

    [Fact]
    public void TheExampleMods_LoadInOrder_AndTheBrokenOneIsRejected()
    {
        ModLoadReport report = Load("otherwild", "example-cordage", "example-hardship", "example-broken");
        string text = ModReportText.Write(report);
        Assert.True(report.Succeeded, text);
        Assert.Equal("otherwild, example-cordage, example-hardship", report.Loaded.ToString());

        // Both override the vine fiber; example-hardship is later, so it wins.
        Assert.Equal(250, FiberMass(report));
        ContentOverride fiber = Assert.Single(report.Overrides, o => o.Id.Value == "otherwild:ITM-CRF-004");
        Assert.Equal("otherwild → example-cordage → example-hardship", fiber.Chain);
        Assert.Equal("example-hardship", Assert.Single(report.Overrides, o => o.Id.Value == "otherwild:flashlight").Winner);
        Assert.Equal(2, report.Overrides.Count);

        // example-cordage's own item and recipe are in, and the sim can use every item.
        Assert.True(report.Registry!.Contains(new ContentId("example-cordage:braided-rope")));
        Assert.True(report.Registry!.Contains(new ContentId("example-cordage:braid-rope")));
        var session = new WorldSession(report.Registry!);
        Assert.Equal(ItemCatalog.For(RepoContent.Registry).All.Count + 1, session.Catalog.All.Count);
        Assert.Equal(250, session.Catalog.Of(new ContentId("otherwild:ITM-CRF-004")).Grams);

        // example-cordage's loot table rolls after all of the default pack's (M1a).
        LootTable loot = LootTable.For(report.Registry!);
        Assert.Equal("example-cordage:cordage-loot", loot.Tables.Last().Value);
        Assert.Equal(LootTable.For(RepoContent.Registry).Rows.Count + 2, loot.Rows.Count);

        // example-broken is rejected for its recipe, and nothing of it loads.
        PackReport broken = report.Find("example-broken")!;
        Assert.Equal(PackStatus.Rejected, broken.Status);
        Assert.Contains(broken.Diagnostics, d => d.Code == DiagnosticCodes.UnresolvedReference && d.Message.Contains("ITM-NOPE-999"));
        Assert.False(report.Registry!.Contains(new ContentId("example-broken:odd-coin")));
    }

    [Fact]
    public void AModsLootTable_PutsItsItemsOnTheIsland_AndTheDefaultRowsRollAsBefore()
    {
        // M1a: a mod adds loot with a table of its own; its rows come after the default pack's, so those roll as they did.
        var mod = new InMemoryContentSource("mods")
            .Add("crates/pack.yaml", "schema: otherwild.pack/v1\nid: crates\nversion: 1.0.0\ndependencies: [otherwild]\ncontent_roots: [items, loot]\n")
            .Add("crates/items/rope-bundle.yaml",
                "schema: otherwild.content/v1\nkind: item\nid: rope-bundle\nname: Rope Bundle\ncategories: [part]\nsize: hand\nmass_g: 500\nvolume_ml: 500\n")
            .Add("crates/loot/aaa-rope.yaml",
                "schema: otherwild.content/v1\nkind: loot_table\nid: aaa-rope\nname: Rope in every workshop\nrows:\n  - {rooms: [otherwild:workshops], chance: 100, item: rope-bundle}\n");
        var folders = new[] { Folders()[0], new PackFolder("mods", mod) };
        ModLoadReport report = SimContent.LoadModSet(folders, new LoadOrder(new[] { "otherwild", "crates" }));
        Assert.True(report.Succeeded, ModReportText.Write(report));

        // its table sorts first by ID, but rolls after the default pack's, because that pack loads first
        LootTable plain = LootTable.For(RepoContent.Registry), modded = LootTable.For(report.Registry!);
        Assert.Equal(plain.Rows.Count + 1, modded.Rows.Count);
        for (int i = 0; i < plain.Rows.Count; i++)
            Assert.True(plain.Rows[i].Spec == modded.Rows[i].Spec && plain.Rows[i].Percent == modded.Rows[i].Percent, $"row {i} moved");
        Assert.Equal("crates:aaa-rope", modded.Rows[modded.Rows.Count - 1].Table);

        IslandWorld world = TestIslands.World("Seed12");
        var before = ItemPlan.Build(world, 1, TestContent.Catalog).All.Select(l => (l.Item.Kind, l.X, l.Y)).ToList();
        var after = ItemPlan.Build(world, 1, ItemCatalog.For(report.Registry!)).All.Select(l => (l.Item.Kind, l.X, l.Y)).ToList();
        var ropes = after.Where(e => e.Kind.Value == "crates:rope-bundle").ToList();
        Assert.NotEmpty(ropes);
        // every default item is still placed, in the same order; the ropes come after them in each room
        var defaults = after.Where(e => e.Kind.Value != "crates:rope-bundle").ToList();
        Assert.Equal(before.Count, defaults.Count);
        Assert.Equal(before.Select(e => e.Kind.Value), defaults.Select(e => e.Kind.Value));
    }

    [Fact]
    public void SwappingTheExamples_SwapsTheWinner()
    {
        ModLoadReport report = Load("otherwild", "example-hardship", "example-cordage");
        Assert.True(report.Succeeded, ModReportText.Write(report));
        Assert.Equal(100, FiberMass(report));
        Assert.Equal("otherwild → example-hardship → example-cordage",
            Assert.Single(report.Overrides, o => o.Id.Value == "otherwild:ITM-CRF-004").Chain);
    }
}
