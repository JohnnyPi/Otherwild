using Otherwild.Sim.Actors;
using Otherwild.Sim.ContentIntegration;
using Otherwild.Sim.World;
using Xunit;

namespace Otherwild.Sim.Tests;

/// <summary>
/// Step 1.11: the state hash sees what it used to miss. An item's tag counted only by its length, so two keycards for
/// different doors with same-length tags hashed alike; and only the newest scent mark counted, so two trails ending
/// the same way hashed alike.
/// </summary>
public class StateHashTests
{
    private static (Simulation Sim, PlayerController Drive, Actor You) Person()
    {
        var sim = new Simulation(TestContent.NewSession(), new WorldMap(20, 20), seed: 3);
        sim.SetWeather(WeatherSettings.Clear);
        var drive = new PlayerController();
        var you = sim.AddActor("You", '@', new TilePos(5, 5), Species.Human, drive, Direction.East);
        sim.RunUntilInputNeeded();
        return (sim, drive, you);
    }

    [Fact]
    public void KeycardsWithSameLengthTags_HashApart()
    {
        ulong WithCard(string tag)
        {
            var (sim, _, you) = Person();
            Assert.True(sim.GiveItem(you, sim.CreateItem(OtherwildItems.Keycard, tag: tag, level: 1)));
            return sim.ComputeStateHash();
        }

        Assert.Equal(WithCard("labA"), WithCard("labA"));
        Assert.NotEqual(WithCard("labA"), WithCard("labB"));
        Assert.NotEqual(WithCard("labA"), WithCard("lab"));
    }

    [Fact]
    public void TwoTrailsEndingAlike_HashApart()
    {
        // south, east, east and east, south, east: the same steps, ending on the same tile facing the same way, by the
        // same last step; only the first marks differ
        ulong Walk(params Direction[] steps)
        {
            var (sim, drive, you) = Person();
            foreach (Direction step in steps)
            {
                drive.Pending = new MoveAction(step);
                sim.RunUntilInputNeeded();
            }
            Assert.Equal(new TilePos(7, 6), you.Position);
            Assert.Equal(Direction.East, you.Facing);
            return sim.ComputeStateHash();
        }

        ulong first = Walk(Direction.South, Direction.East, Direction.East);
        Assert.Equal(first, Walk(Direction.South, Direction.East, Direction.East));
        Assert.NotEqual(first, Walk(Direction.East, Direction.South, Direction.East));
    }
}
