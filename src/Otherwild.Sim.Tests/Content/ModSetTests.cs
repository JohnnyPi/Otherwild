using Otherwild.Content;

namespace Otherwild.Sim.Tests.ContentLibrary;

/// <summary>
/// Mod sets (M0): finding packs in several locations, a load order choosing and ordering them, later packs winning
/// overrides, broken mods rejected with their dependents while the rest load, and a report that says all of it.
/// </summary>
public class ModSetTests
{
    static readonly ModSetOptions Options = new() { Required = ["otherwild"], RequiredReason = "the tests need it" };

    static PackFolder BuiltIn(InMemoryContentSource? source = null) =>
        new("built-in", source ?? TestPacks.DefaultPack(TestPacks.Slice()), BuiltIn: true);

    /// <summary>A mods folder: each pack is a folder with a manifest and files (paths inside the pack).</summary>
    static PackFolder Mods(params (string Folder, string Manifest, (string Path, string Yaml)[] Files)[] packs)
    {
        var source = new InMemoryContentSource("mods");
        foreach (var (folder, manifest, files) in packs)
        {
            source.Add(folder + "/pack.yaml", manifest);
            foreach (var (path, yaml) in files)
                source.Add(folder + "/" + path, yaml);
        }
        return new PackFolder("mods", source);
    }

    static ModLoadReport Load(LoadOrder order, params PackFolder[] folders) => Load(order, Options, folders);

    static ModLoadReport Load(LoadOrder order, ModSetOptions options, params PackFolder[] folders) =>
        ModSetLoader.Load(PackCatalog.Scan(folders), order, options);

    static LoadOrder Order(params string[] ids) => new(ids);

    static string Text(ModLoadReport report) => ModReportText.Write(report);

    static PackReport Pack(ModLoadReport report, string id) =>
        report.Find(id) ?? throw new Xunit.Sdk.XunitException($"No pack {id} in the report:\n{Text(report)}");

    static void AssertLoaded(ModLoadReport report) => Assert.True(report.Succeeded, Text(report));

    // A mod that depends on the default pack and sets the vine fiber's mass.
    static (string, string, (string, string)[]) FiberMod(string id, int mass, string dependencies = "[otherwild]") =>
        (id, TestPacks.Manifest(id, dependencies),
            new[] { ("items/fiber.yaml", TestPacks.Item("otherwild:ITM-CRF-004").Replace("mass_g: 100", $"mass_g: {mass}")) });

    // A mod with one item of its own.
    static (string, string, (string, string)[]) ItemMod(string id, string dependencies = "[otherwild]") =>
        (id, TestPacks.Manifest(id, dependencies), new[] { ("items/thing.yaml", TestPacks.Item("ITM-THG-001")) });

    // A mod whose recipe makes an item nothing defines.
    static (string, string, (string, string)[]) BrokenMod(string id) =>
        (id, TestPacks.Manifest(id, "[otherwild]"),
            new[] { ("recipes/r.yaml", TestPacks.Recipe("RCP-900", input: "otherwild:ITM-CRF-004", output: "otherwild:ITM-NOPE-999")
                .Replace("station: STN-HAND", "station: otherwild:STN-HAND")) });

    static int FiberMass(ModLoadReport report) => report.Registry!.Get<ItemDefinition>("otherwild:ITM-CRF-004").MassG;

    [Fact]
    public void TheDefaultPackAlone_LoadsAsItAlwaysHas()
    {
        var report = Load(Order("otherwild"), BuiltIn());
        AssertLoaded(report);
        var plain = TestPacks.Load(TestPacks.DefaultPack(TestPacks.Slice()));
        Assert.Equal(plain.Registry!.Fingerprint, report.Fingerprint);
        PackReport pack = Pack(report, "otherwild");
        Assert.Equal(PackStatus.Loaded, pack.Status);
        Assert.Equal(1, pack.LoadedPosition);
        Assert.True(pack.Required);
        Assert.True(pack.BuiltIn);
        Assert.Equal(4, pack.Added.Count);
        Assert.Empty(report.Overrides);
        Assert.Equal(0, report.ModsLoaded);
    }

    [Fact]
    public void UnlistedMods_AreDisabled_AndTheRequiredPackLoadsAnyway()
    {
        var report = Load(Order(), BuiltIn(), Mods(ItemMod("mod-a")));
        AssertLoaded(report);
        Assert.Equal("otherwild", report.Loaded.ToString());
        Assert.Equal(PackStatus.Disabled, Pack(report, "mod-a").Status);
        Assert.Contains(report.Notes, n => n.Contains("otherwild is required (the tests need it)"));
    }

    [Fact]
    public void ModsLoadInTheOrderAskedFor_AndTheirContentIsThere()
    {
        var report = Load(Order("otherwild", "mod-b", "mod-a"), BuiltIn(), Mods(ItemMod("mod-a"), ItemMod("mod-b")));
        AssertLoaded(report);
        Assert.Equal("otherwild, mod-b, mod-a", report.Loaded.ToString());
        Assert.True(report.Registry!.Contains(new ContentId("mod-a:ITM-THG-001")));
        Assert.True(report.Registry!.Contains(new ContentId("mod-b:ITM-THG-001")));
        Assert.Equal(2, report.ModsLoaded);
        Assert.Equal(3, Pack(report, "mod-a").LoadedPosition);
        Assert.Single(Pack(report, "mod-a").Added);
    }

    [Fact]
    public void WhenModsOverrideTheSameId_TheLaterOneWins_AndTheReportShowsTheChain()
    {
        PackFolder mods = Mods(FiberMod("one", 111), FiberMod("two", 222));
        var report = Load(Order("otherwild", "one", "two"), BuiltIn(), mods);
        AssertLoaded(report);
        Assert.Equal(222, FiberMass(report));
        ContentOverride o = Assert.Single(report.Overrides);
        Assert.Equal("otherwild → one → two", o.Chain);
        Assert.Single(Pack(report, "one").Overrides);
        Assert.Equal(1, Pack(report, "one").OverriddenByLater);
        Assert.Equal(0, Pack(report, "two").OverriddenByLater);
        Assert.Equal(1, Pack(report, "otherwild").OverriddenByLater);
        string text = Text(report);
        Assert.Contains("otherwild:ITM-CRF-004 (item): otherwild → one → two", text);

        var swapped = Load(Order("otherwild", "two", "one"), BuiltIn(), mods);
        AssertLoaded(swapped);
        Assert.Equal(111, FiberMass(swapped));
        Assert.Equal("otherwild → two → one", Assert.Single(swapped.Overrides).Chain);
        Assert.NotEqual(report.Fingerprint, swapped.Fingerprint);
    }

    [Fact]
    public void AModWithErrors_IsRejected_AndTheRestLoad()
    {
        var report = Load(Order("otherwild", "good", "bad"), BuiltIn(), Mods(ItemMod("good"), BrokenMod("bad")));
        AssertLoaded(report);
        Assert.Equal("otherwild, good", report.Loaded.ToString());
        PackReport bad = Pack(report, "bad");
        Assert.Equal(PackStatus.Rejected, bad.Status);
        Assert.Equal(3, bad.RequestedPosition); // otherwild, good, bad: positions count from 1
        Assert.Null(bad.LoadedPosition);
        ContentDiagnostic error = Assert.Single(bad.Diagnostics, d => d.Severity == ContentSeverity.Error);
        Assert.Equal(DiagnosticCodes.UnresolvedReference, error.Code);
        Assert.StartsWith("bad/recipes/", error.File);
        Assert.Contains("1 error", Assert.Single(bad.Reasons));
        Assert.False(report.Registry!.Contains(new ContentId("bad:RCP-900")));
        Assert.Equal(1, report.Problems);
        string text = Text(report);
        Assert.Contains("Rejected (not loaded)", text);
        Assert.Contains("ITM-NOPE-999", text);
    }

    [Fact]
    public void ModsThatDependOnARejectedMod_AreRejectedToo()
    {
        var report = Load(Order("otherwild", "bad", "child", "grandchild"), BuiltIn(),
            Mods(BrokenMod("bad"), ItemMod("child", "[otherwild, bad]"), ItemMod("grandchild", "[child]")));
        AssertLoaded(report);
        Assert.Equal("otherwild", report.Loaded.ToString());
        Assert.Contains("bad, which was rejected", Assert.Single(Pack(report, "child").Reasons));
        Assert.Contains("child, which was rejected", Assert.Single(Pack(report, "grandchild").Reasons));
    }

    [Fact]
    public void ADependencyThatIsntEnabledOrInstalled_RejectsTheMod()
    {
        var report = Load(Order("otherwild", "child", "orphan"), BuiltIn(),
            Mods(ItemMod("parent"), ItemMod("child", "[otherwild, parent]"), ItemMod("orphan", "[ghost]")));
        AssertLoaded(report);
        Assert.Contains("parent, which is installed but not enabled", Assert.Single(Pack(report, "child").Reasons));
        Assert.Contains("ghost, which isn't installed", Assert.Single(Pack(report, "orphan").Reasons));
        Assert.Equal(PackStatus.Disabled, Pack(report, "parent").Status);
    }

    [Fact]
    public void ADependencyOfTheWrongVersion_RejectsTheMod()
    {
        var report = Load(Order("otherwild", "picky"), BuiltIn(),
            Mods(ItemMod("picky", "[{id: otherwild, version: \">=2.0.0\"}]")));
        AssertLoaded(report);
        Assert.Contains("otherwild 1.0.0 is installed", Assert.Single(Pack(report, "picky").Reasons));
    }

    [Fact]
    public void AModListedBeforeItsDependency_LoadsAfterIt_AndTheReportSaysSo()
    {
        var report = Load(Order("otherwild", "child", "parent"), BuiltIn(),
            Mods(ItemMod("parent"), ItemMod("child", "[otherwild, parent]")));
        AssertLoaded(report);
        Assert.Equal("otherwild, parent, child", report.Loaded.ToString());
        PackReport child = Pack(report, "child");
        Assert.Equal(2, child.RequestedPosition);
        Assert.Equal(3, child.LoadedPosition);
        Assert.Contains("before parent", Assert.Single(child.Reasons));
    }

    [Fact]
    public void PacksInTheLoadOrderThatArentInstalled_AreMissing()
    {
        var report = Load(Order("otherwild", "ghost"), BuiltIn());
        AssertLoaded(report);
        PackReport ghost = Pack(report, "ghost");
        Assert.Equal(PackStatus.Missing, ghost.Status);
        Assert.Equal(2, ghost.RequestedPosition);
        Assert.Contains("Missing", Text(report));
    }

    [Fact]
    public void ARequiredPackWithErrors_StopsEverything()
    {
        var broken = TestPacks.DefaultPack(TestPacks.Slice().With(("recipes/bad.yaml", TestPacks.Recipe("RCP-901", output: "ITM-NOPE-999"))));
        var report = Load(Order("otherwild", "loner", "child"), BuiltIn(broken), Mods(ItemMod("loner", "[]"), ItemMod("child")));
        Assert.False(report.Succeeded);
        Assert.Null(report.Registry);
        Assert.Contains("required pack otherwild", report.Failure);
        Assert.Equal(PackStatus.Rejected, Pack(report, "otherwild").Status);
        Assert.Equal(PackStatus.Blocked, Pack(report, "loner").Status);
        Assert.Equal(PackStatus.Rejected, Pack(report, "child").Status);
        Assert.Contains("NOTHING LOADED", Text(report));
    }

    [Fact]
    public void ARequiredPackThatIsntInstalled_StopsEverything()
    {
        var report = Load(Order("mod-a"), Mods(ItemMod("mod-a", "[]")));
        Assert.False(report.Succeeded);
        Assert.Contains("required pack otherwild isn't installed", report.Failure);
    }

    [Fact]
    public void WithoutRequiredPacks_AnyModCanStandAlone()
    {
        var report = Load(Order("mod-a"), new ModSetOptions(), BuiltIn(), Mods(ItemMod("mod-a", "[]")));
        AssertLoaded(report);
        Assert.Equal("mod-a", report.Loaded.ToString());
        Assert.Equal(PackStatus.Disabled, Pack(report, "otherwild").Status);
    }

    [Fact]
    public void ASecondPackWithTheSameId_IsUnusable_AndTheFirstLoads()
    {
        var report = Load(Order("otherwild"), BuiltIn(), Mods(("copy", TestPacks.Manifest("otherwild"), Array.Empty<(string, string)>())));
        AssertLoaded(report);
        PackReport copy = Assert.Single(report.Packs, p => p.Status == PackStatus.Unusable);
        Assert.Equal("otherwild", copy.Id);
        Assert.Equal("copy", copy.Folder);
        Assert.Contains("already used by built-in/otherwild", Assert.Single(copy.Reasons));
    }

    [Fact]
    public void FoldersThatArentPacks_AreNoted_AndUnreadableManifests_AreUnusable()
    {
        var source = new InMemoryContentSource("mods")
            .Add("notes/readme.txt", "not a pack")
            .Add("broken/pack.yaml", "schema: otherwild.pack/v1\nid: Broken\nversion: 1.0.0\ncontent_roots: [items]\n")
            .Add(LoadOrder.FileName, "a loose file in the mods folder is ignored");
        var report = Load(Order("otherwild"), BuiltIn(), new PackFolder("mods", source));
        AssertLoaded(report);
        Assert.Contains(report.Notes, n => n.StartsWith("mods/notes:") && n.Contains("isn't a pack"));
        PackReport broken = Assert.Single(report.Packs, p => p.Status == PackStatus.Unusable);
        Assert.Equal("broken", broken.Id);
        Assert.Contains(broken.Diagnostics, d => d.Code == DiagnosticCodes.BadValue && d.File == "broken/pack.yaml");
    }

    [Fact]
    public void ItemsTheSimCantUse_RejectTheirMod()
    {
        var options = Options with { MustBeRuntimeReady = d => d is ItemDefinition };
        PackFolder mods = Mods(("odd", TestPacks.Manifest("odd", "[otherwild]"),
            new[] { ("items/gadget.yaml", TestPacks.Item("ITM-GAD-001", "handlers: [made.up]\n")) }));
        var report = Load(Order("otherwild", "odd"), options, BuiltIn(), mods);
        AssertLoaded(report);
        PackReport odd = Pack(report, "odd");
        Assert.Equal(PackStatus.Rejected, odd.Status);
        ContentDiagnostic error = Assert.Single(odd.Diagnostics, d => d.Severity == ContentSeverity.Error);
        Assert.Equal(DiagnosticCodes.NotRuntimeReady, error.Code);
        Assert.Contains("made.up", error.Message);

        // Without the requirement, the item loads (not runtime-ready, a note).
        AssertLoaded(Load(Order("otherwild", "odd"), BuiltIn(), mods));
        Assert.Equal(PackStatus.Loaded, Pack(Load(Order("otherwild", "odd"), BuiltIn(), mods), "odd").Status);
    }

    [Fact]
    public void FoldersWithTheSameNameInTwoLocations_BothLoad_UnderDifferentRoots()
    {
        // The built-in pack's folder is otherwild/; this mod's folder has the same name.
        var report = Load(Order("otherwild", "lookalike"), BuiltIn(), Mods(("otherwild", TestPacks.Manifest("lookalike", "[otherwild]"),
            new[] { ("items/x.yaml", TestPacks.Item("ITM-LOK-001")), ("items/bad.yml", TestPacks.Item("ITM-LOK-002")) })));
        AssertLoaded(report);
        Assert.Equal("otherwild, lookalike", report.Loaded.ToString());
        PackReport lookalike = Pack(report, "lookalike");
        Assert.Equal("otherwild", lookalike.Folder);
        // Its warning (.yml isn't loaded) is its own, under the tagged root.
        Assert.Contains(lookalike.Diagnostics, d => d.Severity == ContentSeverity.Warning && d.File == "otherwild@mods/items/bad.yml");
        Assert.Equal(0, Pack(report, "otherwild").Warnings);
    }

    [Fact]
    public void AnOverrideWithoutTheDependency_RejectsTheMod()
    {
        var report = Load(Order("otherwild", "sneaky"), BuiltIn(), Mods(FiberMod("sneaky", 5, "[]")));
        AssertLoaded(report);
        PackReport sneaky = Pack(report, "sneaky");
        Assert.Equal(PackStatus.Rejected, sneaky.Status);
        Assert.Contains(sneaky.Diagnostics, d => d.Code == DiagnosticCodes.ForeignNamespace);
        Assert.Equal(100, FiberMass(report));
    }

    [Fact]
    public void TheReport_ListsEverySection()
    {
        var report = Load(Order("otherwild", "one", "two", "bad", "ghost"), BuiltIn(),
            Mods(FiberMod("one", 111), FiberMod("two", 222), BrokenMod("bad"), ItemMod("spare")));
        AssertLoaded(report);
        string text = Text(report);
        foreach (string expected in new[]
        {
            "Result: loaded.", "3 packs loaded (2 mods) · 1 rejected · 1 missing · 1 override",
            "Load order asked for: otherwild, one, two, bad, ghost",
            "1. otherwild 1.0.0", "2. one 1.0.0", "3. two 1.0.0", "Overrides (1 ID", "Rejected (not loaded):",
            "Missing (in the load order, not installed):", "Installed but not enabled:", "spare 1.0.0",
        })
            Assert.Contains(expected, text);
        Assert.Equal(report.Summary, text.Split('\n')[0]["Result: loaded. ".Length..]);
    }
}
