using Otherwild.Content;
using Otherwild.Sim.Actors;
using Otherwild.Sim.ContentIntegration;
using Otherwild.Sim.DemoMode;
using Otherwild.Sim.World;
using Otherwild.Sim.World.Generation;

namespace Otherwild.Sim.Testing;

/// <summary>
/// Step 1.12: the saves kept in the test project for step 2.14 to test save migration against. The runner's
/// <c>fixture</c> command plays this and writes the save once; the file is committed and never written again, so it
/// stays a save of today's format (<c>otherwild.expedition/1</c>) however the format moves on.
/// </summary>
public static class SaveFixtures
{
    /// <summary>The v1 expedition save's file name, in <c>src/Otherwild.Sim.Tests/Fixtures/</c>.</summary>
    public const string ExpeditionV1File = "expedition-v1.ows";

    /// <summary>
    /// A short, fixed expedition on the island given (Crosswake Island at 100% for the fixture), landing outside the
    /// coastal service yard with run seed 1: a headlamp switched on, a keycard, a knife aged and worn then dropped,
    /// a few steps (scent) and half an hour's wait. Returns the session, ready to save.
    /// </summary>
    public static WorldSession PlayExpeditionV1(ContentRegistry content, IslandWorld world, IslandChunker chunker, FeatureIndex? features = null)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(chunker);
        var session = new WorldSession(content);
        (double landX, double landY, _) = DemoRun.Landing(world, content, "yard");
        var drive = new PlayerController();
        Simulation sim = IslandExpedition.Start(session, world, chunker, new IslandStart(landX, landY, RunSeed: 1), drive,
            features ?? FeatureIndex.Build(world));
        sim.RunUntilInputNeeded();
        Actor you = sim.Actors.Single(a => a.Controller == drive);
        void Do(ActorAction action)
        {
            drive.Pending = action;
            sim.RunUntilInputNeeded();
        }

        Item lamp = sim.CreateItem(OtherwildItems.Headlamp);
        if (sim.GiveItem(you, lamp))
            Do(new UseItemAction(lamp.Id));
        sim.GiveItem(you, sim.CreateItem(OtherwildItems.Keycard, tag: "lab", level: 2));
        Item knife = sim.CreateItem(OtherwildItems.Knife);
        if (sim.GiveItem(you, knife))
            sim.SetItemCondition(knife, 40, ageYears: 6);
        foreach (Direction step in new[] { Direction.South, Direction.South, Direction.East, Direction.East })
            Do(new MoveAction(step));
        if (you.Inventory.Find(knife.Id) is not null)
            Do(new DropAction(knife.Id));
        Do(new WaitAction(30 * WorldClock.TicksPerGameMinute));
        return session;
    }
}
