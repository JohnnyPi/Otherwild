using Otherwild.Content;
using Otherwild.Sim.Actors;
using Otherwild.Sim.ContentIntegration;
using Otherwild.Sim.World;
using Xunit;

namespace Otherwild.Sim.Tests;

/// <summary>
/// Step 1.7: a host leaving its scene takes all its handlers off the simulation's C# events in one call, so a menu and a
/// new game leave one subscriber per event (until step 3.7 retires these events for the session's observers).
/// </summary>
public class EventSubscriptionTests
{
    /// <summary>A host like the game's Main: it listens to a few events with its own methods.</summary>
    private sealed class Host
    {
        public int Used, Bearings, Blocked;

        public void Listen(Simulation sim)
        {
            sim.ItemUsed += OnItemUsed;
            sim.BearingTaken += OnBearingTaken;
            sim.MoveBlocked += OnMoveBlocked;
        }

        private void OnItemUsed(Actor actor, Item item, ItemUse use, int amount) => Used++;
        private void OnBearingTaken(Actor actor, Item compass, Direction facing) => Bearings++;
        private void OnMoveBlocked(Actor actor, string why) => Blocked++;
    }

    [Fact]
    public void Unsubscribe_TakesOffEveryHandlerOfItsOwner_AndNoOtherOnes()
    {
        var sim = new Simulation(TestContent.NewSession(), new WorldMap(20, 20), seed: 11);
        var drive = new PlayerController();
        Actor you = sim.AddActor("You", '@', new TilePos(5, 5), Species.Human, drive, Direction.East);
        sim.RunUntilInputNeeded();
        Item compass = sim.CreateItem(OtherwildItems.Compass);
        Assert.True(sim.GiveItem(you, compass));

        var leaving = new Host();
        var staying = new Host();
        leaving.Listen(sim);
        leaving.Listen(sim); // twice, as a scene reloaded on the same simulation would
        staying.Listen(sim);
        Assert.Equal(3, sim.SubscriberCounts()["ItemUsed"]);

        Assert.Equal(6, sim.Unsubscribe(leaving));
        Assert.Equal(0, sim.Unsubscribe(leaving));
        var counts = sim.SubscriberCounts();
        Assert.Equal(1, counts["ItemUsed"]);
        Assert.Equal(1, counts["BearingTaken"]);
        Assert.Equal(1, counts["MoveBlocked"]);
        Assert.Equal(3, counts.Count); // nothing else listens

        drive.Pending = new UseItemAction(compass.Id);
        sim.RunUntilInputNeeded();
        Assert.Equal((0, 0), (leaving.Used, leaving.Bearings));
        Assert.Equal((1, 1), (staying.Used, staying.Bearings));

        Assert.Equal(3, sim.Unsubscribe(staying));
        Assert.Empty(sim.SubscriberCounts());
    }
}
