using Otherwild.Content;
using Otherwild.Sim.ContentIntegration;

namespace Otherwild.Sim.Tests.ContentLibrary;

/// <summary>
/// Step 2.2: every item handler checks that the item has what its mechanic reads. A missing field is a load error naming
/// the item, the handler and the field, instead of an item that quietly does nothing (or worse) in play.
/// </summary>
public class ItemHandlerCheckTests
{
    static HandlerContract Contract(string key) =>
        SimContent.Handlers.TryGet(key, out HandlerContract? contract) ? contract : throw new Xunit.Sdk.XunitException($"No handler {key}.");

    static string? Check(string key, ItemDefinition item) => Contract(key).Check!(item);

    static ItemDefinition PackItem(string local) => RepoContent.Registry.Get<ItemDefinition>("otherwild:" + local);

    /// <summary>The item with one thing taken away: a field, a category, another handler, or max_items.</summary>
    static ItemDefinition Without(ItemDefinition d, string what) => what switch
    {
        "food" => d with { Food = null },
        "fill" => d with { Fill = null },
        "fill.unit" => d with { Fill = d.Fill! with { Unit = "uses" } },
        "max_items" => d with { Holds = d.Holds! with { MaxItems = int.MaxValue } },
        "wear" => d with { Wear = null },
        _ when what.StartsWith("category ", StringComparison.Ordinal) =>
            d with { Categories = d.Categories.Where(c => c != what["category ".Length..]).ToArray() },
        _ when what.StartsWith("handler ", StringComparison.Ordinal) =>
            d with { Handlers = d.Handlers.Where(h => h != what["handler ".Length..]).ToArray() },
        _ => throw new ArgumentException($"Can't take away '{what}'.", nameof(what)),
    };

    [Theory]
    [InlineData("use.eat", "mre", "food", "food")]
    [InlineData("use.drink", "water-bottle", "fill", "fill")]
    [InlineData("use.drink", "canteen", "fill.unit", "fill in ml")]
    [InlineData("use.drink", "soda", "category potable", "potable")]
    [InlineData("use.read", "notebook", "category document", "document")]
    [InlineData("use.stop_bleeding", "bandage", "category medical", "medical")]
    [InlineData("use.painkillers", "painkillers", "fill", "fill")]
    [InlineData("use.antibiotics", "antibiotics", "category medical", "medical")]
    [InlineData("use.clean_wounds", "antiseptic", "category medical", "medical")]
    [InlineData("use.dress_wounds", "splint", "category medical", "medical")]
    [InlineData("use.adrenaline", "epi-pen", "category medical", "medical")]
    [InlineData("use.switch_light", "lantern", "max_items", "max_items")]
    [InlineData("use.switch_light", "headlamp", "category light", "light")]
    [InlineData("use.crack", "glow-stick", "handler light.glow_stick", "light.glow_stick")]
    [InlineData("use.light_torch", "torch", "handler light.torch", "light.torch")]
    [InlineData("use.listen", "radio", "max_items", "max_items")]
    [InlineData("treat.first_aid", "first-aid-kit", "category medical", "medical")]
    [InlineData("light.flare", "flare", "category light", "light")]
    [InlineData("light.glow_stick", "glow-stick", "category light", "light")]
    [InlineData("light.flashlight", "flashlight", "max_items", "max_items")]
    [InlineData("light.headlamp", "headlamp", "wear", "wear: head")]
    [InlineData("light.headlamp", "headlamp", "handler use.switch_light", "use.switch_light")]
    [InlineData("light.lantern", "lantern", "handler use.switch_light", "use.switch_light")]
    [InlineData("light.torch", "torch", "handler use.light_torch", "use.light_torch")]
    [InlineData("fire.flame", "lighter", "fill", "fill")]
    [InlineData("fire.extinguish", "fire-extinguisher", "fill", "fill")]
    [InlineData("fuel.jerry_can", "jerry-can", "fill.unit", "fill in L")]
    [InlineData("key.keycard", "keycard", "category key", "key")]
    [InlineData("map.park_map", "park-map", "category document", "document")]
    [InlineData("water.refill", "canteen", "fill", "fill")]
    [InlineData("water.refill", "water-bottle", "category potable", "potable")]
    [InlineData("wear.rain_cover", "poncho", "wear", "wear: body")]
    public void AnItemMissingWhatItsHandlerNeeds_FailsTheCheck(string handler, string item, string takeAway, string field)
    {
        ItemDefinition whole = PackItem(item);
        Assert.Contains(handler, whole.Handlers);
        Assert.Null(Check(handler, whole));

        string? problem = Check(handler, Without(whole, takeAway));
        Assert.NotNull(problem);
        Assert.StartsWith(handler + " needs ", problem);
        Assert.Contains(field, problem);
    }

    [Fact]
    public void EveryItemHandler_HasACheck_AndEveryPackItemPassesIt()
    {
        Assert.Equal(33, ItemHandlers.Contracts.Count);
        foreach (HandlerContract contract in ItemHandlers.Contracts)
        {
            Assert.NotNull(contract.Check);
            // the registry keeps the check (SimContent.Handlers is built from these)
            Assert.NotNull(Contract(contract.Key).Check);
        }
        foreach (ItemDefinition item in RepoContent.Registry.All<ItemDefinition>())
            foreach (string key in item.Handlers)
                Assert.True(Check(key, item) is null, $"{item.Id}: {Check(key, item)}");
    }

    [Fact]
    public void EveryItemHandler_RefusesAFixedItem()
    {
        foreach (HandlerContract contract in ItemHandlers.Contracts)
        {
            string? problem = contract.Check!(PackItem("rope") with { Size = "fixed" });
            Assert.NotNull(problem);
            Assert.StartsWith(contract.Key + " works on an item you carry", problem);
            Assert.Contains("size: fixed", problem);
        }
    }

    [Fact]
    public void ASecondUseHandler_IsRefused_TheFirstIsFine()
    {
        ItemDefinition compass = PackItem("compass") with { Handlers = [ItemHandlers.Bearing, ItemHandlers.TreatWater] };
        Assert.Null(Check(ItemHandlers.Bearing, compass));
        string? problem = Check(ItemHandlers.TreatWater, compass);
        Assert.NotNull(problem);
        Assert.Contains("second use handler after use.bearing", problem);
    }

    [Fact]
    public void AModItemMissingAField_IsALoadError_NamingItemHandlerAndField()
    {
        var mod = new InMemoryContentSource("mods")
            .Add("snacks/pack.yaml", TestPacks.Manifest("snacks", "[otherwild]"))
            .Add("snacks/items/snack.yaml", TestPacks.Item("snack", "handlers: [use.eat]\n").Replace("categories: [part]", "categories: [edible]"));
        var folders = new[]
        {
            new PackFolder("built-in", new FileSystemContentSource(RepoContent.Packs), BuiltIn: true),
            new PackFolder("mods", mod),
        };
        ModLoadReport report = SimContent.LoadModSet(folders, new LoadOrder(new[] { "otherwild", "snacks" }));
        Assert.True(report.Succeeded, ModReportText.Write(report));
        PackReport snacks = report.Find("snacks")!;
        Assert.Equal(PackStatus.Rejected, snacks.Status);
        ContentDiagnostic error = Assert.Single(snacks.Diagnostics, d => d.Severity == ContentSeverity.Error);
        Assert.Equal(DiagnosticCodes.HandlerMismatch, error.Code);
        Assert.Equal("snacks:snack", error.DefinitionId);
        Assert.Contains("snacks:snack: use.eat needs food", error.Message);
    }
}
