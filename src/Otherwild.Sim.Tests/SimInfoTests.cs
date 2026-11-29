using Otherwild.Sim;
using Xunit;

namespace Otherwild.Sim.Tests;

public class SimInfoTests
{
    [Fact]
    public void Version_IsSet()
    {
        Assert.Equal("0.1.0", SimInfo.Version);
    }
}