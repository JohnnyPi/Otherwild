using Otherwild.Content;
using Otherwild.Sim.Actors;
using Otherwild.Sim.ContentIntegration;
using Otherwild.Sim.World;
using Xunit;

namespace Otherwild.Sim.Tests;

/// <summary>
/// P5b: hand recipes, worked at once with what you carry: inputs used up, tools kept, outputs and byproducts made,
/// nothing changed if it's refused. D2b adds three that make tinder with a knife.
/// </summary>
public class ProcessTests
{
    private static readonly ContentId SplitCoconut = new("otherwild:split-coconut");
    private static readonly ContentId FilletFish = new("otherwild:fillet-reef-fish");
    private static readonly ContentId CoconutCordage = new("otherwild:twist-coconut-cordage");
    private static readonly ContentId PalmMat = new("otherwild:weave-palm-mat");
    private static readonly ContentId ShredHusk = new("otherwild:shred-coconut-husk");
    private static readonly ContentId ShaveStick = new("otherwild:shave-stick-tinder");
    private static readonly ContentId ShaveBranch = new("otherwild:shave-branch-tinder");

    private static readonly ContentId CoconutWater = new("otherwild:coconut-water");
    private static readonly ContentId CoconutFlesh = new("otherwild:coconut-flesh");
    private static readonly ContentId Husk = new("otherwild:coconut-husk");
    private static readonly ContentId ReefFish = new("otherwild:reef-fish");
    private static readonly ContentId Fillet = new("otherwild:raw-fish-fillet");
    private static readonly ContentId Cordage = new("otherwild:cordage-spool");
    private static readonly ContentId Frond = new("otherwild:palm-fronds");
    private static readonly ContentId VineFiber = new("otherwild:vine-fiber");
    private static readonly ContentId Mat = new("otherwild:palm-mat");
    private static readonly ContentId Branch = new("otherwild:straight-branch");
    private static readonly ContentId DryTinder = new("otherwild:dry-tinder");

    /// <summary>Does its actions in order, then waits.</summary>
    private sealed class Script(params ActorAction[] actions) : IActorController
    {
        private readonly Queue<ActorAction> _queue = new(actions);

        public ActorAction? Decide(Actor self, Simulation sim) => _queue.Count > 0 ? _queue.Dequeue() : new WaitAction(500);
    }

    /// <summary>Someone in a field with a daypack, working these actions.</summary>
    private static (Simulation Sim, Actor You) Field(params ActorAction[] actions)
    {
        var map = new WorldMap(20, 20);
        var sim = new Simulation(TestContent.NewSession(), map, seed: 3);
        Actor you = sim.AddActor("You", '@', new TilePos(5, 5), Species.Human, new Script(actions),
            loadout: new Loadout("tester", Skills.None, new[] { (OtherwildItems.Daypack, 1) }));
        return (sim, you);
    }

    private static void Give(Simulation sim, Actor actor, ContentId kind, int? amount = null) =>
        Assert.True(sim.GiveItem(actor, sim.CreateItem(kind, amount)), $"couldn't give {kind}");

    private static RecipeDefinition Recipe(ContentId id) => TestContent.Registry.Get<RecipeDefinition>(id.Value);

    [Fact]
    public void TheHandRecipes_AreTheRuntimeReadyTransformsAtYourHands()
    {
        var (sim, _) = Field();
        Assert.Equal(new[]
            {
                "otherwild:fillet-reef-fish", "otherwild:shave-branch-tinder", "otherwild:shave-stick-tinder", "otherwild:shred-coconut-husk",
                "otherwild:split-coconut", "otherwild:twist-coconut-cordage", "otherwild:twist-vine-cordage", "otherwild:weave-palm-mat",
            },
            sim.HandRecipes.Select(r => r.Id.Value));
    }

    [Fact]
    public void AKnife_MakesTinder_FromAHuskAStickOrABranch()
    {
        foreach (var (recipe, input, made) in new[] { (ShredHusk, Husk, 2), (ShaveStick, OtherwildItems.Stick, 1), (ShaveBranch, Branch, 2) })
        {
            var (sim, you) = Field(new ProcessAction(recipe));
            Give(sim, you, input);
            Assert.Equal("you need a knife", sim.ProcessRefusal(you, Recipe(recipe)));
            Give(sim, you, OtherwildItems.Knife);
            Assert.Null(sim.ProcessRefusal(you, Recipe(recipe)));
            sim.RunUntil(100 * 60);
            Assert.Equal(0, you.Inventory.Count(input));
            Assert.Equal(made, you.Inventory.Count(DryTinder));
            Assert.Equal(1, you.Inventory.Count(OtherwildItems.Knife)); // the knife is kept
        }
        Assert.Equal((10, true), PitRules.FuelOf(DryTinder)!.Value);
        Assert.True(PitRules.FuelOf(OtherwildItems.Rag)!.Value.Tinder, "a dry rag catches from a lighter too");
    }

    [Fact]
    public void SplittingACoconut_NeedsAKnife_ThenGivesWaterFleshAndHusk()
    {
        var (sim, you) = Field(new ProcessAction(SplitCoconut));
        Give(sim, you, OtherwildItems.Coconut, 2);
        Assert.Equal("you need a knife", sim.ProcessRefusal(you, Recipe(SplitCoconut)));
        Give(sim, you, OtherwildItems.Knife);
        Assert.Null(sim.ProcessRefusal(you, Recipe(SplitCoconut)));

        var made = new List<GatheredYield>();
        sim.RecipeMade += (_, recipe, what, _) =>
        {
            Assert.Equal(SplitCoconut, recipe.Id);
            made.AddRange(what);
        };
        sim.RunUntil(100 * 60);
        Assert.Equal(1, you.Inventory.Count(OtherwildItems.Coconut));
        Assert.Equal(1, you.Inventory.Count(CoconutWater));
        Assert.Equal(1, you.Inventory.Count(CoconutFlesh));
        Assert.Equal(1, you.Inventory.Count(Husk));
        Assert.Equal(1, you.Inventory.Count(OtherwildItems.Knife)); // the tool is kept
        Assert.Equal(new[] { CoconutWater, CoconutFlesh, Husk }, made.Select(m => m.Kind));
    }

    [Fact]
    public void ARecipe_TakesItsTime()
    {
        var (sim, you) = Field(new ProcessAction(FilletFish), new ProcessAction(FilletFish));
        Give(sim, you, ReefFish, 2);
        Give(sim, you, OtherwildItems.Knife);
        sim.RunUntil(100 * 60); // 60 s: the first fillet (90 s) is done at once, the second waits until it's time
        Assert.Equal(2, you.Inventory.Count(Fillet));
        Assert.Equal(1, you.Inventory.Count(ReefFish));
        sim.RunUntil(100 * 100);
        Assert.Equal(4, you.Inventory.Count(Fillet));
        Assert.Equal(0, you.Inventory.Count(ReefFish));
    }

    [Fact]
    public void ARefusedRecipe_ChangesNothing()
    {
        var (sim, you) = Field(new ProcessAction(CoconutCordage));
        Give(sim, you, Husk, 2);
        Give(sim, you, OtherwildItems.Multitool);
        int made = sim.Items.Made;
        bool happened = false;
        sim.RecipeMade += (_, _, _, _) => happened = true;
        Assert.Equal("you need 3 coconut husks", sim.ProcessRefusal(you, Recipe(CoconutCordage)));
        sim.RunUntil(100 * 30);
        Assert.False(happened);
        Assert.Equal(2, you.Inventory.Count(Husk));
        Assert.Equal(0, you.Inventory.Count(Cordage));
        Assert.Equal(made, sim.Items.Made);
    }

    [Fact]
    public void Cordage_FromHusks_AndAMat_FromFrondsAndVine()
    {
        var (sim, you) = Field(new ProcessAction(CoconutCordage), new ProcessAction(PalmMat));
        Give(sim, you, Husk, 4);
        Give(sim, you, OtherwildItems.Multitool);
        Give(sim, you, Frond, 6);
        Give(sim, you, VineFiber, 2);
        sim.RunUntil(100 * 500);
        Assert.Equal(1, you.Inventory.Count(Cordage));
        Assert.Equal(1, you.Inventory.Count(Husk));
        Assert.Equal(1, you.Inventory.Count(Mat));
        Assert.Equal(1, you.Inventory.Count(Frond));
        Assert.Equal(0, you.Inventory.Count(VineFiber));
    }

    [Fact]
    public void AStationRecipe_IsntWorkedInYourHands()
    {
        var (sim, you) = Field();
        RecipeDefinition cooked = Recipe(SplitCoconut) with { Station = new ContentId("otherwild:STN-HAND-NOT") };
        Assert.Equal("that's worked at a station, not in your hands", sim.ProcessRefusal(you, cooked));
    }
}
