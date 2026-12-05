using Otherwild.Content;

namespace Otherwild.Sim.Tests.ContentLibrary;

/// <summary>Identity across files and packs: duplicates, references, namespaces and explicit replacement.</summary>
public class ReferenceTests
{
    [Fact]
    public void DuplicateIds_AreRejected_NamingBothFiles()
    {
        var result = TestPacks.LoadDefaultPack(
            ("items/a.yaml", TestPacks.Item("ITM-CRF-004")),
            ("items/b.yaml", TestPacks.Item("otherwild:ITM-CRF-004"))); // qualified or not, the same ID
        ContentDiagnostic d = TestPacks.AssertError(result, DiagnosticCodes.DuplicateId);
        Assert.Equal("otherwild/items/b.yaml", d.File);
        Assert.Contains("otherwild/items/a.yaml", d.Message);
    }

    [Fact]
    public void ABrokenReference_IsReported_WithItsFieldAndLine()
    {
        var files = TestPacks.Slice().Where(f => f.Path != "items/vine-fiber.yaml").ToArray();
        ContentDiagnostic d = TestPacks.AssertError(TestPacks.LoadDefaultPack(files), DiagnosticCodes.UnresolvedReference);
        Assert.Equal("otherwild/recipes/twist-vine-cordage.yaml", d.File);
        Assert.Equal(9, d.Line);
        Assert.Equal("otherwild:RCP-022 references unregistered item otherwild:ITM-CRF-004 (inputs[0].item).", d.Message);
        Assert.StartsWith("OW-CONTENT-014 ERROR otherwild/recipes/twist-vine-cordage.yaml:9:", d.ToString());
    }

    [Fact]
    public void AReferenceToTheWrongKind_IsRejected()
    {
        string recipe = TestPacks.Recipe("RCP-022").Replace("station: STN-HAND", "station: ITM-CRF-004");
        var files = TestPacks.Slice()[..3].With(("recipes/r.yaml", recipe));
        Assert.Equal("otherwild:RCP-022 needs a station at station, but otherwild:ITM-CRF-004 is an item.",
            TestPacks.AssertError(TestPacks.LoadDefaultPack(files), DiagnosticCodes.WrongKind).Message);
    }

    [Fact]
    public void AReferenceThatIsntAnId_IsRejected()
    {
        string recipe = TestPacks.Recipe("RCP-022", input: "Vine Fiber");
        TestPacks.AssertError(TestPacks.LoadDefaultPack(TestPacks.Slice()[..3].With(("recipes/r.yaml", recipe))), DiagnosticCodes.BadId);
    }

    [Fact]
    public void CrossPackReferences_NeedADeclaredDependency()
    {
        string recipe = TestPacks.Recipe("RCP-100", input: "otherwild:ITM-CRF-004", output: "otherwild:ITM-MAT-006")
            .Replace("station: STN-HAND", "station: otherwild:STN-HAND");
        InMemoryContentSource Source(string dependencies) => TestPacks.DefaultPack(TestPacks.Slice())
            .Add("extra/pack.yaml", TestPacks.Manifest("extra", dependencies))
            .Add("extra/recipes/r.yaml", recipe);

        ContentDiagnostic d = TestPacks.AssertError(TestPacks.Load(Source("[]")), DiagnosticCodes.UndeclaredDependency);
        Assert.Contains("extra:RCP-100", d.Message);
        var result = TestPacks.Load(Source("[otherwild]"));
        TestPacks.AssertLoads(result);
        Assert.Equal("otherwild:STN-HAND", result.Registry!.Get<RecipeDefinition>("extra:RCP-100").Station.Value);
    }

    [Fact]
    public void ABareReference_MeansThisPack()
    {
        // In pack extra, a bare ITM-CRF-004 is extra:ITM-CRF-004, which doesn't exist, even though otherwild has one.
        var source = TestPacks.DefaultPack(TestPacks.Slice())
            .Add("extra/pack.yaml", TestPacks.Manifest("extra", "[otherwild]"))
            .Add("extra/recipes/r.yaml", TestPacks.Recipe("RCP-100", output: "otherwild:ITM-MAT-006").Replace("station: STN-HAND", "station: otherwild:STN-HAND"));
        Assert.Contains("extra:ITM-CRF-004", TestPacks.AssertError(TestPacks.Load(source), DiagnosticCodes.UnresolvedReference).Message);
    }

    [Fact]
    public void ADefinitionInAnotherPacksNamespace_NeedsThatPackAsADependency()
    {
        var source = TestPacks.DefaultPack(TestPacks.Slice())
            .Add("extra/pack.yaml", TestPacks.Manifest("extra", "[]"))
            .Add("extra/items/fiber.yaml", TestPacks.Item("otherwild:ITM-CRF-004"));
        Assert.Contains("dependencies", TestPacks.AssertError(TestPacks.Load(source), DiagnosticCodes.ForeignNamespace).Message);
    }

    [Fact]
    public void AnOverride_DoesntNeedReplaces_AndIsRecorded()
    {
        // M0: writing the owner's namespace is enough, when the owner is a dependency.
        var source = TestPacks.DefaultPack(TestPacks.Slice())
            .Add("extra/pack.yaml", TestPacks.Manifest("extra", "[otherwild]"))
            .Add("extra/items/fiber.yaml", TestPacks.Item("otherwild:ITM-CRF-004").Replace("mass_g: 100", "mass_g: 175"));
        var result = TestPacks.Load(source);
        TestPacks.AssertLoads(result);
        var fiber = result.Registry!.Get<ItemDefinition>("otherwild:ITM-CRF-004");
        Assert.Equal(175, fiber.MassG);
        Assert.Equal("extra", fiber.PackId);
        ContentOverride o = Assert.Single(result.Registry!.Overrides);
        Assert.Equal("otherwild:ITM-CRF-004", o.Id.Value);
        Assert.Equal(ContentKinds.Item, o.Kind);
        Assert.Equal("otherwild extra", string.Join(" ", o.Packs));
        Assert.Equal("extra", o.Winner);
    }

    [Fact]
    public void Replaces_SwapsInTheReplacement()
    {
        var source = TestPacks.DefaultPack(TestPacks.Slice())
            .Add("extra/pack.yaml", TestPacks.Manifest("extra", "[otherwild]", "replaces:\n  - otherwild:ITM-CRF-004\n"))
            .Add("extra/items/fiber.yaml", TestPacks.Item("otherwild:ITM-CRF-004").Replace("mass_g: 100", "mass_g: 175"));
        var result = TestPacks.Load(source);
        TestPacks.AssertLoads(result);
        var fiber = result.Registry!.Get<ItemDefinition>("otherwild:ITM-CRF-004");
        Assert.Equal(175, fiber.MassG);
        Assert.Equal("extra", fiber.PackId);
        Assert.Equal(4, result.Registry!.Count);
    }

    [Fact]
    public void Replaces_IsChecked()
    {
        InMemoryContentSource Source(string dependencies, string replaces, string item) => TestPacks.DefaultPack(TestPacks.Slice())
            .Add("extra/pack.yaml", TestPacks.Manifest("extra", dependencies, $"replaces:\n  - {replaces}\n"))
            .Add("extra/items/x.yaml", item);
        string fiber = TestPacks.Item("otherwild:ITM-CRF-004");

        // Not a dependency of the replacing pack.
        TestPacks.AssertError(TestPacks.Load(Source("[]", "otherwild:ITM-CRF-004", fiber)), DiagnosticCodes.Replace);
        // Listed, but nothing in the pack defines it.
        TestPacks.AssertError(TestPacks.Load(Source("[otherwild]", "otherwild:ITM-CRF-004", TestPacks.Item("ITM-NEW-001"))), DiagnosticCodes.Replace);
        // Nothing to replace.
        TestPacks.AssertError(TestPacks.Load(Source("[otherwild]", "otherwild:ITM-CRF-999", TestPacks.Item("otherwild:ITM-CRF-999"))), DiagnosticCodes.Replace);
        // A different kind.
        string station = TestPacks.Hand.Replace("id: STN-HAND", "id: otherwild:ITM-CRF-004");
        TestPacks.AssertError(TestPacks.Load(Source("[otherwild]", "otherwild:ITM-CRF-004", station)), DiagnosticCodes.Replace);
        // Its own namespace.
        TestPacks.AssertError(TestPacks.Load(Source("[otherwild]", "extra:ITM-NEW-001", TestPacks.Item("ITM-NEW-001"))), DiagnosticCodes.Replace);
    }

    [Fact]
    public void SeveralPacks_CanOverrideOneId_AndTheLastInLoadOrderWins()
    {
        var source = TestPacks.DefaultPack(TestPacks.Slice());
        foreach (var (pack, mass) in new[] { ("one", 111), ("two", 222) })
            source.Add($"{pack}/pack.yaml", TestPacks.Manifest(pack, "[otherwild]", "replaces:\n  - otherwild:ITM-CRF-004\n"))
                .Add($"{pack}/items/fiber.yaml", TestPacks.Item("otherwild:ITM-CRF-004").Replace("mass_g: 100", $"mass_g: {mass}"));

        // No load order: by priority, then ID, so two comes last.
        var byId = TestPacks.Load(source);
        TestPacks.AssertLoads(byId);
        Assert.Equal(222, byId.Registry!.Get<ItemDefinition>("otherwild:ITM-CRF-004").MassG);
        Assert.Equal("otherwild one two", string.Join(" ", Assert.Single(byId.Registry!.Overrides).Packs));

        // A load order puts one last.
        var ordered = TestPacks.Load(source, ContentLoadOptions.Authoring with { PreferredOrder = ["otherwild", "two", "one"] });
        TestPacks.AssertLoads(ordered);
        Assert.Equal(111, ordered.Registry!.Get<ItemDefinition>("otherwild:ITM-CRF-004").MassG);
        ContentOverride o = Assert.Single(ordered.Registry!.Overrides);
        Assert.Equal("otherwild → two → one", o.Chain);
        Assert.True(o.IsOverriddenAfter("two"));
        Assert.False(o.IsOverriddenAfter("one"));
        Assert.Equal("two", o.Before("one"));
    }

    [Fact]
    public void APackCantOverrideTheSameIdTwice()
    {
        var source = TestPacks.DefaultPack(TestPacks.Slice())
            .Add("extra/pack.yaml", TestPacks.Manifest("extra", "[otherwild]"))
            .Add("extra/items/a.yaml", TestPacks.Item("otherwild:ITM-CRF-004"))
            .Add("extra/items/b.yaml", TestPacks.Item("otherwild:ITM-CRF-004"));
        Assert.Contains("twice", TestPacks.AssertError(TestPacks.Load(source), DiagnosticCodes.DuplicateId).Message);
    }
}
