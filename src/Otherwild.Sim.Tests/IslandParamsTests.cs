using Otherwild.Sim.World.Generation;
using Xunit;

namespace Otherwild.Sim.Tests;

/// <summary>
/// Step 1.17: settings that can't make an island are turned away, with a clear message, before any grid is allocated
/// (open item from the 21 Nov generator review). Every island the game and the tests make still passes.
/// </summary>
public class IslandParamsTests
{
    [Fact]
    public void BadSettings_FailWithAClearMessage_BeforeAnyGrid()
    {
        Assert.Null(new IslandParams().Problem());
        foreach (IslandParams good in TestIslands.Cases.Values)
            Assert.Null(good.Problem());

        IslandParams[] bad =
        [
            new() { Scale = 0 },
            new() { Scale = -50 },
            new() { Scale = double.NaN },
            new() { Scale = double.PositiveInfinity },
            new() { Cell = 0 },
            new() { Cell = double.NaN },
            new() { Scale = 100, Cell = 1 },      // 86 000 by 62 000 cells: would never finish allocating
            new() { Scale = 1 },                  // 7 by 5 cells: too small to be an island
            new() { Peak = 0 },
            new() { Pali = 1.5 },
            new() { Rain = -1 },
            new() { Iterations = -3 },
            new() { Warp = double.NegativeInfinity },
        ];
        foreach (IslandParams p in bad)
        {
            Assert.NotNull(p.Problem());
            var e = Assert.Throws<ArgumentException>(() => IslandWorld.Generate(p));
            Assert.StartsWith(p.Problem()!, e.Message, StringComparison.Ordinal);
        }
        Assert.Contains("size", new IslandParams { Scale = 0 }.Problem(), StringComparison.Ordinal);
        Assert.Contains("Cell", new IslandParams { Cell = double.NaN }.Problem(), StringComparison.Ordinal);
    }
}
