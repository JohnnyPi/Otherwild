using Otherwild.Content;
using Otherwild.Sim.ContentIntegration;

namespace Otherwild.Sim.Tests.ContentLibrary;

/// <summary>
/// Step 2.1: the game loads content in runtime mode, so every definition of every kind must be runtime-ready, not only
/// the items. A mod with a recipe, source or device whose handler this build doesn't know (a misspelling), or with a
/// draft narrative entry, is rejected whole at load time, with every mod that depends on it; the rest still load.
/// </summary>
public class RuntimeLoadTests
{
    static PackFolder BuiltIn() => new("built-in", new FileSystemContentSource(RepoContent.Packs), BuiltIn: true);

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

    static string Text(ModLoadReport report) => ModReportText.Write(report);

    static PackReport Pack(ModLoadReport report, string id) =>
        report.Find(id) ?? throw new Xunit.Sdk.XunitException($"No pack {id} in the report:\n{Text(report)}");

    /// <summary>A recipe that turns the default pack's vine fiber into <paramref name="output"/>, by hand.</summary>
    static string Recipe(string id, string output, string handler) =>
        TestPacks.Recipe(id, input: "otherwild:vine-fiber", output: output, handler: handler)
            .Replace("station: STN-HAND", "station: otherwild:hand");

    /// <summary>One definition of this kind, runtime-ready or not: a misspelled handler, or a draft.</summary>
    static (string Path, string Yaml, string Id) Definition(string kind, bool ready) => kind switch
    {
        "recipe" => ("recipes/r.yaml", Recipe("RCP-900", "thing", ready ? "process.transform" : "process.transfrom"), "odd:RCP-900"),
        "resource_source" => ("sources/s.yaml", $$"""
            schema: otherwild.content/v1
            kind: resource_source
            id: SRC-900
            name: Odd Thicket
            handler: {{(ready ? "resource.harvest" : "resource.harvst")}}
            renewal: {mode: finite, max_batches: 1}
            yields: [{item: otherwild:vine-fiber, min_quantity: 2, max_quantity: 5}]
            """.ReplaceLineEndings("\n"), "odd:SRC-900"),
        "device" => ("devices/d.yaml", $$"""
            schema: otherwild.content/v1
            kind: device
            id: DEV-900
            name: Odd Controller
            handler: {{(ready ? "device.install_and_activate" : "device.install_and_activat")}}
            required_parts: [{item: otherwild:main-pump-regulator, quantity: 1}]
            requirements: {power: available}
            states: [offline, ready, active]
            facts_when_active:
              - predicate: lit
                args: [self]
            """.ReplaceLineEndings("\n"), "odd:DEV-900"),
        "narrative" => ("narrative/n.yaml", $$"""
            schema: otherwild.content/v1
            kind: narrative
            id: MEN-01-N01
            form: document
            presentation: journal
            status: {{(ready ? "ready" : "draft")}}
            title: The North Enclosure
            facility: MEN
            source:
              kind: world_object
              ref: MEN-OBSERVATION-BLIND
            document:
              author: Dr. Sera Okonkwo
              severity: personal
              body: "The paddock was empty again at sunrise."
            """.ReplaceLineEndings("\n"), "odd:MEN-01-N01"),
        _ => throw new ArgumentException($"No test definition of kind {kind}.", nameof(kind)),
    };

    [Fact]
    public void AModRecipe_WithAMisspelledHandler_IsRejectedWhole_WithItsDependents()
    {
        PackFolder mods = Mods(
            ("ropes", TestPacks.Manifest("ropes", "[otherwild]"), new[]
            {
                ("items/rope.yaml", TestPacks.Item("rope")),
                ("recipes/braid-rope.yaml", Recipe("braid-rope", "rope", "process.transfrom")),
            }),
            ("ropes-dyed", TestPacks.Manifest("ropes-dyed", "[otherwild, ropes]"), new[] { ("items/dyed-rope.yaml", TestPacks.Item("dyed-rope")) }),
            ("crates", TestPacks.Manifest("crates", "[otherwild]"), new[] { ("items/crate.yaml", TestPacks.Item("crate")) }));
        var folders = new[] { BuiltIn(), mods };
        var order = new LoadOrder(new[] { "otherwild", "ropes", "ropes-dyed", "crates" });

        ModLoadReport report = SimContent.LoadModSet(folders, order);
        string text = Text(report);
        Assert.True(report.Succeeded, text);
        Assert.Equal("otherwild, crates", report.Loaded.ToString());

        // ropes is rejected for its recipe: the one error names the recipe and the handler, and nothing of it loads.
        PackReport ropes = Pack(report, "ropes");
        Assert.Equal(PackStatus.Rejected, ropes.Status);
        ContentDiagnostic error = Assert.Single(ropes.Diagnostics, d => d.Severity == ContentSeverity.Error);
        Assert.Equal(DiagnosticCodes.NotRuntimeReady, error.Code);
        Assert.Equal("ropes:braid-rope", error.DefinitionId);
        Assert.Contains("process.transfrom", error.Message);
        Assert.False(report.Registry!.Contains(new ContentId("ropes:rope")));
        Assert.False(report.Registry!.Contains(new ContentId("ropes:braid-rope")));

        // ropes-dyed depends on it, so it goes too; crates doesn't, and loads.
        PackReport dyed = Pack(report, "ropes-dyed");
        Assert.Equal(PackStatus.Rejected, dyed.Status);
        Assert.Contains("It needs pack ropes, which was rejected.", dyed.Reasons);
        Assert.False(report.Registry!.Contains(new ContentId("ropes-dyed:dyed-rope")));
        Assert.True(report.Registry!.Contains(new ContentId("crates:crate")));

        // Runtime mode is what rejects it: the same set in authoring mode loads ropes, its recipe merely noted.
        ModLoadReport authoring = ModSetLoader.Load(PackCatalog.Scan(folders), order,
            SimContent.ModOptions with { Content = SimContent.Options(ContentMode.Authoring) });
        Assert.Equal("otherwild, ropes, ropes-dyed, crates", authoring.Loaded.ToString());
    }

    [Theory]
    [InlineData("recipe")]
    [InlineData("resource_source")]
    [InlineData("device")]
    [InlineData("narrative")]
    public void EveryKind_MustBeRuntimeReady_ForAModToLoad(string kind)
    {
        ModLoadReport Load(bool ready)
        {
            var (path, yaml, _) = Definition(kind, ready);
            PackFolder mods = Mods(("odd", TestPacks.Manifest("odd", "[otherwild]"), new[]
            {
                ("items/thing.yaml", TestPacks.Item("thing")),
                (path, yaml),
            }));
            return SimContent.LoadModSet(new[] { BuiltIn(), mods }, new LoadOrder(new[] { "otherwild", "odd" }));
        }

        string id = Definition(kind, ready: true).Id;
        ModLoadReport good = Load(ready: true);
        Assert.True(good.Succeeded, Text(good));
        Assert.Equal(PackStatus.Loaded, Pack(good, "odd").Status);
        Assert.True(good.Registry!.Contains(new ContentId(id)), Text(good));

        ModLoadReport bad = Load(ready: false);
        Assert.True(bad.Succeeded, Text(bad));
        PackReport odd = Pack(bad, "odd");
        Assert.Equal(PackStatus.Rejected, odd.Status);
        ContentDiagnostic error = Assert.Single(odd.Diagnostics, d => d.Severity == ContentSeverity.Error);
        Assert.Equal(DiagnosticCodes.NotRuntimeReady, error.Code);
        Assert.Equal(id, error.DefinitionId);
        Assert.False(bad.Registry!.Contains(new ContentId("odd:thing")));
    }

    [Fact]
    public void LoadForPlay_RefusesWhatIsntRuntimeReady_AndTheRepoPacksAreClean()
    {
        var files = TestPacks.Slice().Where(f => !f.Path.StartsWith("recipes/", StringComparison.Ordinal)).ToArray()
            .With(("recipes/twist-vine-cordage.yaml", TestPacks.Recipe("RCP-022", handler: "process.transfrom")));
        InMemoryContentSource source = TestPacks.DefaultPack(files);

        // Authoring mode notes it; the load for play refuses it.
        ContentLoadResult authoring = TestPacks.Load(source, SimContent.Options(ContentMode.Authoring));
        TestPacks.AssertLoads(authoring);
        TestPacks.AssertDiagnostic(authoring, DiagnosticCodes.NotRuntimeReady, ContentSeverity.Note);
        Assert.Contains("process.transfrom", TestPacks.AssertError(SimContent.LoadForPlay(source), DiagnosticCodes.NotRuntimeReady).Message);

        // The game's own packs load for play with nothing to say.
        ContentLoadResult repo = SimContent.LoadForPlay(new FileSystemContentSource(RepoContent.Packs));
        TestPacks.AssertLoads(repo);
        Assert.Empty(repo.Diagnostics);
        Assert.Equal(RepoContent.Registry.Fingerprint, repo.Registry!.Fingerprint);
    }
}
