using Otherwild.Content;
using Otherwild.Sim.ContentIntegration;

namespace Otherwild.Sim.Tests.ContentLibrary;

/// <summary>
/// The game's own packs in the repo's content/packs: they always load, the only thing between them and a runtime
/// load is the handlers P5 adds (the item handlers already exist), the crosswalk agrees with them, and Godot's copy (when a build has made one) is
/// the same bytes.
/// </summary>
public class RepoPackTests
{
    static readonly string Root = RepoContent.Root;
    static readonly string Packs = RepoContent.Packs;

    static ContentLoadResult LoadRepo(ContentMode mode) => RepoContent.Load(mode);

    [Fact]
    public void TheRepoPacks_LoadWithNothingButNotes()
    {
        var result = LoadRepo(ContentMode.Authoring);
        TestPacks.AssertLoads(result);
        Assert.DoesNotContain(result.Diagnostics, d => d.Severity != ContentSeverity.Note);
        ContentRegistry registry = result.Registry!;
        Assert.Equal("otherwild", Assert.Single(registry.Packs).Id);
        foreach (string kind in ContentKinds.All)
            Assert.True(registry.Definitions.Any(d => d.Kind == kind), $"content/packs has no {kind}.");
        // Every P5 handler is here now (devices last, in P5d), so nothing waits.
        Assert.Empty(registry.NotRuntimeReady);
    }

    [Fact]
    public void TheRepoPacks_LoadAtRunTime_OnceTheirHandlersExist()
    {
        var implemented = HandlerRegistry.Default.Contracts.Select(c => c.Key).ToArray();
        var options = SimContent.Options(ContentMode.Runtime) with { Handlers = SimContent.Handlers.WithImplemented(implemented) };
        var result = RepoContent.Load(options);
        TestPacks.AssertLoads(result);
        Assert.Empty(result.Diagnostics);
    }

    [Fact]
    public void TheCrosswalk_AndTheSourceIds_Agree()
    {
        // content/tooling/crosswalk.csv: old,new,reason. Every row's new ID exists and lists the old one in source_ids or
        // keeps it as its catalog code (step 2.5); every source_id and catalog code in the packs is either the
        // definition's own ID or a row of the crosswalk.
        ContentRegistry registry = RepoContent.Registry;
        var rows = File.ReadAllLines(Path.Combine(Root, "content", "tooling", "crosswalk.csv"))
            .Skip(1).Where(line => line.Trim().Length > 0)
            .Select(line => line.Split(',', 3))
            .ToList();
        Assert.NotEmpty(rows);
        foreach (string[] row in rows)
        {
            Assert.True(registry.TryGet<ContentDefinition>(new ContentId(row[1]), out var definition), $"crosswalk: {row[1]} isn't defined.");
            Assert.True(definition!.SourceIds.Contains(row[0]) || definition.Catalog == row[0],
                $"crosswalk: {row[1]} has neither {row[0]} in its source_ids nor catalog: {row[0]}.");
        }
        var mapped = rows.Select(row => (Old: row[0], New: row[1])).ToHashSet();
        foreach (ContentDefinition d in registry.Definitions)
            foreach (string old in d.SourceIds)
                Assert.True(d.Id.Local == old || mapped.Contains((old, d.Id.Value)),
                    $"{d.Id} lists {old} in source_ids, but content/tooling/crosswalk.csv has no {old},{d.Id} row.");
        foreach (ContentDefinition d in registry.Definitions)
            if (d.Catalog is { } code)
                Assert.True(mapped.Contains((code, d.Id.Value)), $"{d.Id} has catalog: {code}, but content/tooling/crosswalk.csv has no {code},{d.Id} row.");
    }

    [Fact]
    public void EveryIdInThePack_IsKebabCase_AndTheOldCodesAreAliases()
    {
        // step 2.5: no catalog codes as IDs any more; the 55 that were keep them in catalog:, and each is an alias
        ContentRegistry registry = RepoContent.Registry;
        var kebab = new System.Text.RegularExpressions.Regex(@"^[a-z0-9]+(-[a-z0-9]+)*\z");
        Assert.All(registry.Definitions, d => Assert.True(kebab.IsMatch(d.Id.Local), $"{d.Id} isn't kebab-case."));
        var renamed = registry.Definitions.Where(d => d.Catalog is not null).ToList();
        Assert.Equal(55, renamed.Count);
        Assert.Equal(55, registry.Aliases.Count);
        foreach (ContentDefinition d in renamed)
        {
            var old = new ContentId("otherwild:" + d.Catalog);
            Assert.Equal(d.Id, registry.Resolve(old));
            Assert.False(registry.Contains(old));
        }
        Assert.Equal(new ContentId("otherwild:vine-fiber"), registry.Resolve(new ContentId("otherwild:ITM-CRF-004")));
        Assert.Equal(new ContentId("otherwild:hand"), registry.Resolve(new ContentId("otherwild:STN-HAND")));
        Assert.Equal(new ContentId("otherwild:make-coconut-fish-meal"), registry.Resolve(new ContentId("otherwild:RCP-016")));
        Assert.Equal(new ContentId("otherwild:coconut-fish-meal"), registry.Resolve(new ContentId("otherwild:ITM-CRF-070")));
    }

    [Fact]
    public void GodotsCopy_IsTheSameBytes_WhenABuildHasMadeIt()
    {
        // The Godot project's build copies content/packs to godot/Content/packs (Otherwild.csproj, CopyContentPacks),
        // and a solution build makes it before the tests run. Godot reads the copy; GameContent checks the fingerprint.
        string copy = Path.Combine(Root, "godot", "Content", "packs");
        if (!Directory.Exists(copy))
            return; // only the Sim projects were built: nothing to compare
        static List<string> Files(string folder) => Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(folder, f).Replace('\\', '/'))
            .OrderBy(p => p, StringComparer.Ordinal)
            .ToList();
        List<string> source = Files(Packs), copied = Files(copy);
        Assert.Equal(source, copied);
        foreach (string file in source)
            Assert.True(File.ReadAllBytes(Path.Combine(Packs, file)).SequenceEqual(File.ReadAllBytes(Path.Combine(copy, file))),
                $"godot/Content/packs/{file} differs from content/packs/{file}: build the Godot project to recopy.");
        Assert.Equal(RepoContent.Registry.Fingerprint,
            ContentLoader.LoadFrom(new FileSystemContentSource(copy), SimContent.Options(ContentMode.Authoring)).Registry!.Fingerprint);
    }
}
