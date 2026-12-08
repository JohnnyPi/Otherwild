using Otherwild.Sim.Actors;
using Otherwild.Sim.Snapshots;
using Otherwild.Sim.Testing;
using Otherwild.Sim.Tests.ContentLibrary;
using Otherwild.Sim.World.Generation;
using Xunit;

namespace Otherwild.Sim.Tests;

/// <summary>
/// Step 1.12: the v1 expedition save kept for step 2.14's migrations. It's written once by the runner's fixture command
/// and committed; this checks it's there, is a v1 save of the default island, and, while the content and generator
/// still match it, puts back and saves again unchanged.
/// </summary>
public class SaveFixtureTests
{
    private static readonly string FixturePath =
        Path.Combine(RepoContent.Root, "src", "Otherwild.Sim.Tests", "Fixtures", SaveFixtures.ExpeditionV1File);

    [Fact]
    public void TheV1ExpeditionFixture_IsThere_AndPutsBack()
    {
        Assert.True(File.Exists(FixturePath),
            $"{FixturePath} is missing: run 'dotnet run --project src/Otherwild.Runner -- fixture' once and commit the file.");
        ExpeditionSave save = ExpeditionSnapshot.Read(File.ReadAllBytes(FixturePath));
        Assert.Equal("otherwild.expedition/1", save.Format);
        Assert.Equal(new IslandParams(), save.Island);

        // once the content or the generator moves on, this build refuses it: putting it back then is step 2.14's job
        if (ExpeditionSnapshot.Refusal(save, TestContent.Registry) is not null)
            return;
        Simulation back = ExpeditionSnapshot.Restore(TestContent.NewSession(), save, TestIslands.World("Default"),
            TestIslands.Chunker("Default"), new PlayerController());
        Assert.Contains(back.Actors.Single().Inventory.All, i => i.Tag == "lab");
        Simulation again = ExpeditionSnapshot.Restore(TestContent.NewSession(), ExpeditionSnapshot.Read(ExpeditionSnapshot.Save(back.Session)),
            TestIslands.World("Default"), TestIslands.Chunker("Default"), new PlayerController());
        Assert.Equal(back.ComputeStateHash(), again.ComputeStateHash());
        Assert.Equal(ExpeditionSnapshot.ToJson(back.Session), ExpeditionSnapshot.ToJson(again.Session));
    }
}
