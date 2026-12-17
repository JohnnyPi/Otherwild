using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Otherwild.Content;
using Otherwild.Sim.Actors;
using Otherwild.Sim.Snapshots;
using Otherwild.Sim.World;
using Otherwild.Sim.World.Generation;

namespace Otherwild.Sim.Tests.ContentLibrary;

/// <summary>
/// Step 2.5a: a definition can keep the catalog code it used to be known by (<c>catalog: ITM-CRF-004</c>). The code
/// becomes an alias in the definition's namespace, so an old save's IDs can be put right; in content an old ID is
/// still an error, one that names the new ID.
/// </summary>
public class AliasTests
{
    static readonly ContentId Fiber = new("otherwild:vine-fiber");
    static readonly ContentId OldFiber = new("otherwild:ITM-CRF-004");

    /// <summary>The slice with vine fiber renamed: kebab-case ID, the old code kept, and the recipe pointing at the new ID.</summary>
    static (string Path, string Yaml)[] RenamedSlice(string fiberExtra = "catalog: ITM-CRF-004\n") =>
    [
        ("items/vine-fiber.yaml", TestPacks.Item("vine-fiber", fiberExtra)),
        ("items/cordage-spool.yaml", TestPacks.Item("ITM-MAT-006")),
        ("stations/hand.yaml", TestPacks.Hand),
        ("recipes/twist-vine-cordage.yaml", TestPacks.Recipe("RCP-022", input: "vine-fiber")),
    ];

    [Fact]
    public void ACatalogCode_IsKept_AndMakesAnAlias_InItsNamespace()
    {
        ContentLoadResult result = TestPacks.LoadDefaultPack(RenamedSlice());
        TestPacks.AssertLoads(result);
        ContentRegistry registry = result.Registry!;

        Assert.Equal("ITM-CRF-004", registry.Get<ItemDefinition>(Fiber).Catalog);
        Assert.Null(registry.Get<ItemDefinition>("otherwild:ITM-MAT-006").Catalog);
        var alias = Assert.Single(registry.Aliases);
        Assert.Equal(OldFiber, alias.Key);
        Assert.Equal(Fiber, alias.Value);

        Assert.Equal(Fiber, registry.Resolve(OldFiber));
        Assert.Equal(Fiber, registry.Resolve(Fiber));
        Assert.Equal(new ContentId("otherwild:ITM-MAT-006"), registry.Resolve(new ContentId("otherwild:ITM-MAT-006")));
        Assert.False(registry.Contains(OldFiber)); // an alias isn't a definition
    }

    [Fact]
    public void ACatalogCode_IsInTheFingerprint_OnlyWhenGiven()
    {
        string Fingerprint(string extra)
        {
            ContentLoadResult result = TestPacks.LoadDefaultPack(RenamedSlice(extra));
            TestPacks.AssertLoads(result);
            return result.Registry!.Fingerprint;
        }

        // without one, nothing is written, so every fingerprint made before step 2.5 stays as it was
        Assert.Equal(Fingerprint(""), Fingerprint(""));
        Assert.NotEqual(Fingerprint(""), Fingerprint("catalog: ITM-CRF-004\n"));
        Assert.NotEqual(Fingerprint("catalog: ITM-CRF-004\n"), Fingerprint("catalog: ITM-CRF-099\n"));
    }

    [Theory]
    [InlineData("catalog: itm-crf-004\n")]
    [InlineData("catalog: ITM\n")]
    [InlineData("catalog: otherwild:ITM-CRF-004\n")]
    [InlineData("catalog: [ITM-CRF-004]\n")]
    public void ACatalogCode_MustLookLikeOne(string extra)
    {
        ContentDiagnostic error = TestPacks.AssertError(TestPacks.LoadDefaultPack(RenamedSlice(extra)), DiagnosticCodes.BadValue);
        Assert.Contains("catalog", error.Message);
    }

    [Theory]
    [InlineData("its own ID", "items/vine-fiber.yaml", "")]
    [InlineData("another definition's ID", "items/old.yaml", "ITM-CRF-004")]
    [InlineData("another definition's catalog code", "items/other.yaml", "other-fiber")]
    public void AnAlias_NamesOneThing(string clash, string path, string otherId)
    {
        (string Path, string Yaml)[] files = clash switch
        {
            "its own ID" => RenamedSlice().Select(f => f.Path == path ? (path, TestPacks.Item("ITM-CRF-004", "catalog: ITM-CRF-004\n")) : f)
                .Append(("items/fiber-again.yaml", TestPacks.Item("vine-fiber"))).ToArray(),
            "another definition's ID" => RenamedSlice().With((path, TestPacks.Item(otherId))),
            _ => RenamedSlice().With((path, TestPacks.Item(otherId, "catalog: ITM-CRF-004\n"))),
        };
        ContentDiagnostic error = TestPacks.AssertError(TestPacks.LoadDefaultPack(files), DiagnosticCodes.AliasClash);
        Assert.Contains("catalog: ITM-CRF-004", error.Message);
    }

    [Fact]
    public void AnOldIdInContent_IsStillAnError_ThatNamesTheNewOne()
    {
        // only saves go through aliases: a pack must say what it means
        var files = RenamedSlice().Select(f => f.Path.StartsWith("recipes/", StringComparison.Ordinal)
            ? (f.Path, TestPacks.Recipe("RCP-022", input: "ITM-CRF-004")) : f).ToArray();
        ContentDiagnostic error = TestPacks.AssertError(TestPacks.LoadDefaultPack(files), DiagnosticCodes.UnresolvedReference);
        Assert.Contains("otherwild:ITM-CRF-004", error.Message);
        Assert.Contains("it was renamed otherwild:vine-fiber", error.Message);
    }

    [Fact]
    public void AnOverride_KeepsTheAlias_AndAModsCodes_AreInItsOwnNamespace()
    {
        InMemoryContentSource source = TestPacks.DefaultPack(RenamedSlice());
        source.Add("addon/pack.yaml", TestPacks.Manifest("addon", "[otherwild]"));
        source.Add("addon/items/vine-fiber.yaml", TestPacks.Item("otherwild:vine-fiber", "description: Tougher.\n"));
        source.Add("addon/items/rope.yaml", TestPacks.Item("rope", "catalog: ITM-ADD-001\n"));
        ContentLoadResult result = TestPacks.Load(source);
        TestPacks.AssertLoads(result);
        ContentRegistry registry = result.Registry!;

        Assert.Equal("Tougher.", registry.Get<ItemDefinition>(Fiber).Description);
        Assert.Null(registry.Get<ItemDefinition>(Fiber).Catalog);
        Assert.Equal(Fiber, registry.Resolve(OldFiber));
        Assert.Equal(new ContentId("addon:rope"), registry.Resolve(new ContentId("addon:ITM-ADD-001")));
        Assert.Equal(new ContentId("otherwild:ITM-ADD-001"), registry.Resolve(new ContentId("otherwild:ITM-ADD-001")));
        Assert.Equal(2, registry.Aliases.Count);
    }

    [Fact]
    public void ASavesOldIds_BecomeTheNewOnes_WhereverTheyAre_AndNothingElseChanges()
    {
        JsonNode doc = JsonNode.Parse("""
            {
              "kind": "otherwild:ITM-CRF-004",
              "items": [ { "kind": "otherwild:ITM-CRF-004", "in": [ { "kind": "otherwild:ITM-CRF-004" } ] }, "otherwild:ITM-CRF-004" ],
              "otherwild:ITM-CRF-004": 1,
              "near": [ "otherwild:ITM-CRF-0045", "ITM-CRF-004", "addon:ITM-CRF-004", 4, true, null ]
            }
            """)!;
        var aliases = new Dictionary<ContentId, ContentId> { [OldFiber] = Fiber };

        Assert.Equal(4, SaveAliases.Apply(doc, aliases));
        string text = doc.ToJsonString();
        Assert.Equal(4, Regex.Matches(text, "\"otherwild:vine-fiber\"").Count);
        Assert.Contains("\"otherwild:ITM-CRF-004\":1", text); // keys aren't IDs in a save, so they're left alone
        Assert.Contains("[\"otherwild:ITM-CRF-0045\",\"ITM-CRF-004\",\"addon:ITM-CRF-004\",4,true,null]", text);
        Assert.Equal(0, SaveAliases.Apply(doc, aliases)); // once is enough
        Assert.Equal(0, SaveAliases.Apply(doc, new Dictionary<ContentId, ContentId>()));
    }

    /// <summary>
    /// A real expedition on Default, landed in the coastal service yard, as JSON. The yard's parts store always has the
    /// main pump's regulator (main-pump-regulator, once ITM-ADM-001), so the save always holds renamed content.
    /// </summary>
    static (Simulation Sim, string Json) RealSave()
    {
        IslandWorld world = TestIslands.World("Default");
        IndexedRoom room = RoomIndex.Build(world).Rooms.First(r => r.Kind == "yard" && r.Name == "Electrical bench");
        Simulation sim = IslandExpedition.Start(TestContent.NewSession(), world, TestIslands.Chunker("Default"),
            new IslandStart((room.X0 + room.X1) / 2.0 + 0.5, (room.Y0 + room.Y1) / 2.0 + 0.5, RunSeed: 9), new PlayerController());
        sim.RunUntilInputNeeded();
        return (sim, ExpeditionSnapshot.ToJson(sim.Session));
    }

    [Fact]
    public void ARealSave_HasEveryCopyOfAnId_Rewritten()
    {
        // a real expedition: every place the save keeps a content ID is reached, however deep
        var (sim, json) = RealSave();
        Item carried = sim.Actors.Single().Inventory.All.First();
        string old = carried.Kind.Value;
        int copies = Regex.Matches(json, Regex.Escape($"\"{old}\"")).Count;
        Assert.True(copies > 0, $"{old} isn't in the save");

        JsonNode doc = JsonNode.Parse(json)!;
        var renamed = new ContentId("otherwild:zz-renamed-for-the-test");
        Assert.Equal(copies, SaveAliases.Apply(doc, new Dictionary<ContentId, ContentId> { [carried.Kind] = renamed }));
        string after = doc.ToJsonString();
        Assert.DoesNotContain($"\"{old}\"", after);
        Assert.Equal(copies, Regex.Matches(after, Regex.Escape($"\"{renamed.Value}\"")).Count);
    }

    [Fact]
    public void ASaveWithTheOldIds_ComesBackToTodays_ThroughThePacksAliases()
    {
        // step 2.5's rename, undone in a real save: every renamed ID written as it was before. The default pack's
        // aliases bring it back to exactly the save of today.
        string today = RealSave().Json;
        string old = today;
        int written = 0;
        foreach (var (was, now) in TestContent.Registry.Aliases)
        {
            written += Regex.Matches(old, Regex.Escape($"\"{now.Value}\"")).Count;
            old = old.Replace($"\"{now.Value}\"", $"\"{was.Value}\"", StringComparison.Ordinal);
        }
        Assert.True(written > 0, "the save has none of the renamed content");

        JsonNode doc = JsonNode.Parse(old)!;
        Assert.Equal(written, SaveAliases.Apply(doc, TestContent.Registry.Aliases));
        Assert.Equal(JsonNode.Parse(today)!.ToJsonString(), doc.ToJsonString());
    }
}
