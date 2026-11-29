using System.Text;
using BlueHarvest.Sim.Actors;
using BlueHarvest.Sim.Campaigns;
using BlueHarvest.Sim.Injuries;
using BlueHarvest.Sim.Snapshots;
using BlueHarvest.Sim.World.Generation;
using Xunit;

namespace BlueHarvest.Sim.Tests;

/// <summary>
/// P3d: the saves behind the front menu and the play scene. Three slots and the profile, "Continue", the easy
/// save-anywhere save (loaded only while the survivor lives), and a run's end paying the profile once.
/// </summary>
public class CampaignStoreTests
{
    /// <summary>Files in memory; each write is a second later than the last.</summary>
    private sealed class MemoryFiles : ISaveFiles
    {
        private readonly Dictionary<string, (byte[] Data, long At)> _files = new(StringComparer.Ordinal);
        private long _clock = 1_800_000_000;

        public byte[]? Read(string path) => _files.TryGetValue(path, out var f) ? f.Data : null;

        public void Write(string path, byte[] data) => _files[path] = (data.ToArray(), ++_clock);

        public void Delete(string path) => _files.Remove(path);

        public long? WrittenAt(string path) => _files.TryGetValue(path, out var f) ? f.At : null;

        public IEnumerable<string> Paths => _files.Keys.OrderBy(p => p, StringComparer.Ordinal);
    }

    private static (IslandCampaign Campaign, Simulation Sim, Actor Survivor) Begin(CampaignStore store, PlayerProfile profile,
        int slot, string island = "Default", CampaignDifficulty difficulty = CampaignDifficulty.Normal)
    {
        IslandWorld world = TestIslands.World(island);
        Site court = world.Works.Sites.First(s => s.Kind == "court");
        IslandCampaign campaign = store.NewCampaign(slot, world.Params, difficulty, profile);
        Simulation sim = campaign.StartExpedition(TestContent.NewSession(), world, TestIslands.Chunker(island),
            new IslandStart(court.X, court.Y + court.R + 6, RunSeed: 5), new PlayerController());
        sim.RunUntilInputNeeded();
        return (campaign, sim, sim.Actors[campaign.Current!.ActorId]);
    }

    private static void Kill(Simulation sim, Actor you)
    {
        sim.Injure(you, BodySection.Head, Severity.Red, bleeding: true, "a fall");
        sim.Injure(you, BodySection.Head, Severity.Red, bleeding: true, "a fall");
    }

    private static Simulation Restore(CampaignFile file, string island = "Default") =>
        file.Restore(TestContent.NewSession(), TestIslands.World(island), TestIslands.Chunker(island), new PlayerController());

    [Fact]
    public void TheSlots_ShowWhatTheyKeep_AndContinueGoesToTheLatestGameStillToPlay()
    {
        var files = new MemoryFiles();
        var store = new CampaignStore(files);
        var profile = new PlayerProfile();
        Assert.All(store.Slots(), s => Assert.Equal(SlotState.Empty, s.State));
        Assert.Null(store.MostRecent());

        var (first, _, _) = Begin(store, profile, slot: 1);
        store.Save(first);
        files.Write(CampaignSlots.PathOf(2), Encoding.UTF8.GetBytes("not a save"));
        IReadOnlyList<SlotSummary> slots = store.Slots();
        Assert.Equal(SlotState.Kept, slots[0].State);
        Assert.Equal(first.Island.Seed, slots[0].Header!.Seed);
        Assert.Equal(CampaignPhase.Exploring, slots[0].Header!.Phase);
        Assert.Equal(SlotState.Unreadable, slots[1].State);
        Assert.NotNull(slots[1].Problem);
        Assert.False(slots[1].CanContinue);
        Assert.Equal(SlotState.Empty, slots[2].State);
        Assert.Equal(1, store.MostRecent()!.Slot);

        // a game saved later is the one to continue; an ended run (its intermission still to pass) counts too
        var (third, sim3, you3) = Begin(store, profile, slot: 3, island: "Seed12");
        Kill(sim3, you3);
        store.EndOfRun(third, profile);
        Assert.Equal(CampaignPhase.Ended, store.Slots()[2].Header!.Phase);
        Assert.Equal(3, store.MostRecent()!.Slot);
        store.Save(first);
        Assert.Equal(1, store.MostRecent()!.Slot);

        store.Delete(2);
        Assert.Equal(SlotState.Empty, store.Slots()[1].State);
        Assert.Throws<InvalidOperationException>(() => store.Open(2));
    }

    [Fact]
    public void ANewCampaign_TakesItsOwnSeed_IsNamedByTheProfile_AndKeepsItsDifficulty()
    {
        var store = new CampaignStore(new MemoryFiles());
        var profile = new PlayerProfile();
        var (campaign, _, _) = Begin(store, profile, slot: 2, difficulty: CampaignDifficulty.Hardcore);
        store.Save(campaign);
        Assert.Equal("campaign:1", campaign.Id);

        // another slot can't take the same island; the slot itself can (it would be replaced)
        Assert.Throws<InvalidOperationException>(() =>
            store.NewCampaign(1, TestIslands.World("Default").Params, CampaignDifficulty.Easy, profile));
        Assert.Null(store.WhyNot(2, TestIslands.World("Default").Params));
        Assert.Equal("campaign:2", store.NewCampaign(1, TestIslands.World("Seed12").Params, CampaignDifficulty.Easy, profile).Id);

        CampaignFile back = store.Open(2);
        Assert.Equal(CampaignDifficulty.Hardcore, back.Campaign.Difficulty);
        Assert.Equal(CampaignDifficulty.Hardcore, back.Header.Difficulty);
        Restore(back);
        Assert.Equal(CampaignSave.ToJson(campaign), CampaignSave.ToJson(back.Campaign));

        Assert.True(DifficultyRules.HasQuickSlot(CampaignDifficulty.Unlimited));
        Assert.True(DifficultyRules.HasQuickSlot(CampaignDifficulty.Easy));
        Assert.False(DifficultyRules.HasQuickSlot(CampaignDifficulty.Normal));
        Assert.Equal(new int?[] { null, 20, 10, 0, -10 }, Enum.GetValues<CampaignDifficulty>().Select(DifficultyRules.PointBudget));
    }

    [Fact]
    public void TheSaveAnywhereSave_IsForEasyCampaigns_AndLoadsOnlyWhileTheSurvivorLives()
    {
        var store = new CampaignStore(new MemoryFiles());
        var profile = new PlayerProfile();

        var (normal, _, _) = Begin(store, profile, slot: 1);
        Assert.False(CampaignStore.QuickSlotOpen(normal));
        Assert.Throws<InvalidOperationException>(() => store.SaveQuick(normal));
        Assert.Throws<InvalidOperationException>(() => store.OpenQuick(normal));

        var (easy, sim, you) = Begin(store, profile, slot: 2, island: "Seed12", difficulty: CampaignDifficulty.Easy);
        Assert.True(CampaignStore.QuickSlotOpen(easy));
        Assert.Throws<InvalidOperationException>(() => store.OpenQuick(easy)); // nothing saved yet
        sim.RunUntil(sim.CurrentTick + 600);
        store.SaveQuick(easy);
        string savedThen = CampaignSave.ToJson(easy);
        Assert.True(store.HasQuick(2));
        Assert.True(store.Slots()[1].HasQuickSave);

        // play on, then load it: the game is as it was when saved
        sim.RunUntil(sim.CurrentTick + 6000);
        CampaignFile quick = store.OpenQuick(easy);
        Restore(quick, "Seed12");
        Assert.Equal(savedThen, CampaignSave.ToJson(quick.Campaign));

        // once the survivor dies the end stands: no load, no save, and the save-anywhere save is gone
        Kill(sim, you);
        Assert.Equal(CampaignPhase.Ended, easy.Phase);
        Assert.Throws<InvalidOperationException>(() => store.OpenQuick(easy));
        Assert.Throws<InvalidOperationException>(() => store.SaveQuick(easy));
        store.EndOfRun(easy, profile);
        Assert.False(store.HasQuick(2));
    }

    [Fact]
    public void ARunsEnd_PaysTheProfileOnce_AndSavesBoth()
    {
        var files = new MemoryFiles();
        var store = new CampaignStore(files);
        var (profile, problem) = store.LoadProfile();
        Assert.Null(problem);
        var (campaign, sim, you) = Begin(store, profile, slot: 1);
        Assert.Throws<InvalidOperationException>(() => store.EndOfRun(campaign, profile)); // still going
        Kill(sim, you);

        Assert.Equal(WalletOutcome.Applied, Assert.Single(store.EndOfRun(campaign, profile)).Outcome);
        Assert.Equal(WalletOutcome.AlreadyApplied, Assert.Single(store.EndOfRun(campaign, profile)).Outcome);
        Assert.Equal(CampaignPhase.Ended, store.Open(1).Campaign.Phase);

        // loaded again, the campaign settles with the saved profile without paying twice
        var (again, _) = store.LoadProfile();
        Assert.Single(again.Ledger);
        Assert.Equal(1, again.CampaignsMade);
        CampaignFile file = store.Open(1);
        Restore(file);
        Assert.Equal(WalletOutcome.AlreadyApplied, Assert.Single(store.Settle(file.Campaign, again)).Outcome);
        Assert.Single(store.LoadProfile().Profile.Ledger);
    }

    [Fact]
    public void AProfileThatCantBeRead_IsKeptAside_NeverWrittenOver()
    {
        var files = new MemoryFiles();
        var store = new CampaignStore(files);
        byte[] damaged = Encoding.UTF8.GetBytes("not a profile");
        files.Write(CampaignSlots.ProfilePath, damaged);

        var (profile, problem) = store.LoadProfile();
        Assert.NotNull(problem);
        Assert.Empty(profile.Ledger);
        Assert.Equal(damaged, files.Read(CampaignSlots.ProfilePath + ".unreadable"));
        Assert.Null(files.Read(CampaignSlots.ProfilePath));

        store.SaveProfile(profile);
        Assert.Null(store.LoadProfile().Problem);
        Assert.Equal(damaged, files.Read(CampaignSlots.ProfilePath + ".unreadable"));
        Assert.Equal(new[] { CampaignSlots.ProfilePath, CampaignSlots.ProfilePath + ".unreadable" }, files.Paths);
    }
}
