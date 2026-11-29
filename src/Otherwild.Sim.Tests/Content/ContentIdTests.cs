using Otherwild.Content;
using Otherwild.Sim.Core;
using Otherwild.Sim.World;

namespace Otherwild.Sim.Tests.ContentLibrary;

public class ContentIdTests
{
    [Theory]
    [InlineData("otherwild:ITM-CRF-004")]
    [InlineData("otherwild:first-aid-kit")]
    [InlineData("otherwild:battery-aa")]
    [InlineData("otherwild:magazine-9mm")]
    [InlineData("otherwild:MEN-01-N01")]
    [InlineData("island-mysteries:RUIN-01")]
    [InlineData("jdoe.raptor-pack:raptor-call")]
    public void TryParse_AcceptsTheContractForms(string text)
    {
        Assert.True(ContentId.TryParse(text, out ContentId id));
        Assert.Equal(text, id.Value);
        Assert.Equal(text[..text.IndexOf(':')], id.Namespace);
    }

    [Theory]
    [InlineData("ITM-CRF-004")]       // not qualified
    [InlineData("Otherwild:knife")]        // namespace not lower case
    [InlineData("otherwild:Knife")]        // neither kebab case nor a catalog ID
    [InlineData("otherwild:ITM_CRF_004")]  // underscores
    [InlineData("otherwild:knife-")]       // trailing hyphen
    [InlineData("otherwild:I-1")]          // catalog prefixes are 2 to 4 letters
    [InlineData("otherwild::knife")]
    [InlineData(":knife")]
    [InlineData("otherwild:")]
    [InlineData("otherwild:knife\n")]      // a trailing newline never slips through
    [InlineData("a:b:c")]
    [InlineData("1otherwild:knife")]       // a namespace starts with a letter
    public void TryParse_RejectsEverythingElse(string text)
    {
        Assert.False(ContentId.TryParse(text, out _));
    }

    [Fact]
    public void TryParse_RejectsIdsOver64Characters()
    {
        string local = "item-" + new string('a', 49);
        Assert.True(ContentId.TryParse("otherwild:" + local, out _)); // 64
        Assert.False(ContentId.TryParse("otherwild:" + local + "a", out _)); // 65
    }

    [Fact]
    public void TryResolve_QualifiesBareIdsWithThePackNamespace()
    {
        Assert.True(ContentId.TryResolve("ITM-CRF-004", "otherwild", out ContentId bare));
        Assert.Equal("otherwild:ITM-CRF-004", bare.Value);
        Assert.True(ContentId.TryResolve("other:knife", "otherwild", out ContentId qualified));
        Assert.Equal("other:knife", qualified.Value);
        Assert.Equal("knife", qualified.Local);
    }

    [Fact]
    public void ContentTime_MatchesTheSimClock()
    {
        // The content library can't reference the sim, so it keeps its own copy of the contract's tick rates.
        Assert.Equal(Ticks.PerSecond, ContentTime.TicksPerActionSecond);
        Assert.Equal(WorldClock.TicksPerGameMinute, ContentTime.TicksPerGameMinute);
    }
}
