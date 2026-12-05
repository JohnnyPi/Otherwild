using Otherwild.Content;
using Otherwild.Sim.Actors;
using Otherwild.Sim.ContentIntegration;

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

        // example-broken is rejected for its recipe, and nothing of it loads.
        PackReport broken = report.Find("example-broken")!;
        Assert.Equal(PackStatus.Rejected, broken.Status);
        Assert.Contains(broken.Diagnostics, d => d.Code == DiagnosticCodes.UnresolvedReference && d.Message.Contains("ITM-NOPE-999"));
        Assert.False(report.Registry!.Contains(new ContentId("example-broken:odd-coin")));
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
