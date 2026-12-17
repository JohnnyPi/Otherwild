using Otherwild.Content;
using Otherwild.Sim.Actors;
using Otherwild.Sim.ContentIntegration;
using Otherwild.Sim.World.Generation;

namespace Otherwild.Sim.Tests.ContentLibrary;

/// <summary>
/// Step 2.4: loot rows' <c>sites</c> and <c>room_names</c>, and room groups' rooms, are checked against the facilities and
/// rooms the generator builds. A misspelled room name is a load error, not a room that quietly never gets its loot.
/// </summary>
public class PlaceCheckTests
{
    static ModLoadReport LoadWith(string path, string yaml)
    {
        var mod = new InMemoryContentSource("mods")
            .Add("places/pack.yaml", "schema: otherwild.pack/v1\nid: places\nversion: 1.0.0\ndependencies: [otherwild]\ncontent_roots: [loot, room-groups]\n")
            .Add("places/" + path, yaml);
        var folders = new[]
        {
            new PackFolder("built-in", new FileSystemContentSource(RepoContent.Packs), BuiltIn: true),
            new PackFolder("mods", mod),
        };
        return SimContent.LoadModSet(folders, new LoadOrder(new[] { "otherwild", "places" }));
    }

    static string LootRow(string row) =>
        "schema: otherwild.content/v1\nkind: loot_table\nid: zzz-extra\nname: Extra\nrows:\n  - " + row + "\n";

    static string Group(string rooms) =>
        "schema: otherwild.content/v1\nkind: room_group\nid: benches\nname: Benches\nrooms: " + rooms + "\n";

    [Fact]
    public void ThePlaces_AreEveryRoomAndFacilityKind_TheGeneratorBuilds()
    {
        PlaceNames places = SimContent.Places;
        IslandWorld world = TestIslands.World("Default");
        foreach (var site in world.Works.Sites)
            Assert.True(places.HasSite(site.Kind), $"{site.Name} is a {site.Kind}, which the places don't know.");
        Assert.True(places.HasSite(FacilityPrograms.TransitKind));
        Assert.True(places.HasSite(FacilityPrograms.PaddockKind));
        RoomIndex rooms = RoomIndex.Build(world);
        Assert.NotEmpty(rooms.Rooms);
        foreach (IndexedRoom room in rooms.Rooms)
            Assert.True(places.HasRoom(room.Name), $"{room.Title}: the places don't know a room called '{room.Name}'.");

        Assert.True(places.HasRoom("Bunk room*"));
        Assert.True(places.HasRoom("Electrical bench"));
        Assert.False(places.HasRoom("Electrical"));
        Assert.False(places.HasRoom("Bunkroom*"));
        Assert.False(places.HasSite("Yard"));
    }

    [Theory]
    [InlineData("loot/zzz-extra.yaml", "{room_names: [\"Store\"], chance: 100, item: otherwild:vine-fiber}", "\"Store\"", "\"Stor\"", "room_names has 'Stor'")]
    [InlineData("loot/zzz-extra.yaml", "{room_names: [\"Store\"], sites: [yard], chance: 100, item: otherwild:vine-fiber}", "[yard]", "[yrd]", "sites has 'yrd'")]
    [InlineData("room-groups/benches.yaml", "[\"Workshop floor\", \"Electrical bench\"]", "\"Workshop floor\"", "\"Workshop flor\"", "room 'Workshop flor'")]
    public void AMisspelledPlace_IsALoadError_NotZeroLoot(string path, string good, string word, string misspelled, string message)
    {
        string Yaml(string text) => path.StartsWith("loot/", StringComparison.Ordinal) ? LootRow(text) : Group(text);

        ModLoadReport fine = LoadWith(path, Yaml(good));
        Assert.True(fine.Succeeded, ModReportText.Write(fine));
        Assert.Equal(PackStatus.Loaded, fine.Find("places")?.Status);

        ModLoadReport report = LoadWith(path, Yaml(good.Replace(word, misspelled)));
        Assert.True(report.Succeeded, ModReportText.Write(report));
        PackReport places = report.Find("places")!;
        Assert.Equal(PackStatus.Rejected, places.Status);
        ContentDiagnostic error = Assert.Single(places.Diagnostics, d => d.Severity == ContentSeverity.Error);
        Assert.Equal(DiagnosticCodes.UnknownPlace, error.Code);
        Assert.Contains(message, error.Message);
    }

    [Fact]
    public void WithoutPlaces_TheContentLibraryLeavesNamesAlone()
    {
        // the content library can't know the world: only a host that passes its places (the sim does) gets the check
        var files = TestPacks.Slice().With(("loot/zzz-extra.yaml", LootRow("{room_names: [\"Stor\"], chance: 100, item: ITM-CRF-004}")));
        TestPacks.AssertLoads(TestPacks.Load(TestPacks.DefaultPack(files)));
        var options = ContentLoadOptions.Authoring with { Places = SimContent.Places };
        Assert.Contains("room_names has 'Stor'", TestPacks.AssertError(TestPacks.Load(TestPacks.DefaultPack(files), options), DiagnosticCodes.UnknownPlace).Message);
    }

    [Fact]
    public void AViewingStationsRooms_ArePaddockRooms_ForLoot_AsTheRoomIndexHasThem()
    {
        // A32: loot rolled a paddock's viewing station as transit while the room index called it paddock
        IslandWorld world = TestIslands.World("Default");
        Assert.NotEmpty(world.Works.Paddocks);
        var stations = RoomIndex.Build(world).Rooms.Where(r => r.Name is "Viewing gallery" or "Keeper's room").ToList();
        Assert.NotEmpty(stations);
        Assert.All(stations, r => Assert.Equal(FacilityPrograms.PaddockKind, r.Kind));

        int InViewingStations(string sites)
        {
            ModLoadReport report = LoadWith("loot/zzz-extra.yaml",
                LootRow("{room_names: [\"Viewing gallery\", \"Keeper's room\"], sites: [" + sites + "], chance: 100, item: otherwild:vine-fiber, count: 7}"));
            Assert.True(report.Succeeded, ModReportText.Write(report));
            Assert.Equal(PackStatus.Loaded, report.Find("places")?.Status);
            var marker = new ContentId("otherwild:vine-fiber");
            return ItemPlan.Build(world, runSeed: 1, items: ItemCatalog.For(report.Registry!)).All
                .Where(l => stations.Any(r => r.Contains(l.X, l.Y)))
                .SelectMany(l => l.Item.SelfAndNested())
                .Where(i => i.Kind == marker)
                .Sum(i => i.Amount);
        }

        int asPaddock = InViewingStations(FacilityPrograms.PaddockKind);
        int asTransit = InViewingStations(FacilityPrograms.TransitKind);
        Assert.True(asPaddock > asTransit, $"a row for paddocks put {asPaddock} in viewing stations, a row for transit {asTransit}");
    }
}
