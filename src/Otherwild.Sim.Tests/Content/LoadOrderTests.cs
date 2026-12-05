using Otherwild.Content;

namespace Otherwild.Sim.Tests.ContentLibrary;

/// <summary>The load order file (M0): load_order.yaml, which the Mods screen writes.</summary>
public class LoadOrderTests
{
    [Fact]
    public void ALoadOrder_RoundTripsThroughItsFile()
    {
        var order = new LoadOrder(new[] { "otherwild", "jdoe.raptor-pack", "null", "example-cordage" });
        string text = order.ToYaml();
        LoadOrder? back = LoadOrder.Read(text, LoadOrder.FileName, out var diagnostics);
        Assert.True(back is not null, string.Join("\n", diagnostics));
        Assert.True(order.SameAs(back!), $"{order} became {back}");
        Assert.Equal("null", back!.Enabled[2]); // quoted, so it's a pack ID, not YAML's null
        Assert.Empty(diagnostics);
    }

    [Fact]
    public void AnEmptyLoadOrder_RoundTrips()
    {
        LoadOrder? back = LoadOrder.Read(new LoadOrder(Array.Empty<string>()).ToYaml(), LoadOrder.FileName, out _);
        Assert.NotNull(back);
        Assert.Empty(back!.Enabled);
    }

    [Fact]
    public void CrlfFiles_ReadTheSame()
    {
        string text = new LoadOrder(new[] { "otherwild", "mod-a" }).ToYaml().ReplaceLineEndings("\r\n");
        LoadOrder? back = LoadOrder.Read(text, LoadOrder.FileName, out _);
        Assert.Equal("otherwild, mod-a", back?.ToString());
    }

    [Fact]
    public void EachPackIsListedOnce_AndCanBeMovedOrSwitched()
    {
        var order = new LoadOrder(new[] { "a", "b", "a", "c" });
        Assert.Equal("a, b, c", order.ToString());
        Assert.Equal("b, a, c", order.Moved("b", -1).ToString());
        Assert.Equal("b, c, a", order.Moved("a", 5).ToString()); // clamped to the end
        Assert.Same(order, order.Moved("a", -1)); // already first
        Assert.Same(order, order.Moved("ghost", 1));
        Assert.Equal("a, c", order.WithEnabled("b", false).ToString());
        Assert.Equal("a, b, c, d", order.WithEnabled("d", true).ToString());
        Assert.Same(order, order.WithEnabled("c", true));
        Assert.True(order.IsEnabled("c"));
        Assert.False(order.IsEnabled("d"));
    }

    [Theory]
    [InlineData("schema: otherwild.load-order/v2\nenabled: [otherwild]\n", DiagnosticCodes.LoadOrder)]
    [InlineData("- otherwild\n", DiagnosticCodes.LoadOrder)]
    [InlineData("schema: otherwild.load-order/v1\n", DiagnosticCodes.MissingField)]
    [InlineData("schema: otherwild.load-order/v1\nenabled: [Otherwild]\n", DiagnosticCodes.BadValue)]
    [InlineData("schema: otherwild.load-order/v1\nenabled: [otherwild]\ndisabled: [mod-a]\n", DiagnosticCodes.UnknownField)]
    [InlineData("schema: otherwild.load-order/v1\nenabled: [otherwild\n", DiagnosticCodes.YamlSyntax)]
    public void BadLoadOrderFiles_AreRefused(string text, string code)
    {
        LoadOrder? order = LoadOrder.Read(text, LoadOrder.FileName, out var diagnostics);
        Assert.Null(order);
        Assert.Contains(diagnostics, d => d.Code == code && d.Severity == ContentSeverity.Error && d.File == LoadOrder.FileName);
    }
}
