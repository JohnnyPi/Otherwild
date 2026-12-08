using Otherwild.Sim.Snapshots;
using Otherwild.Sim.World.Generation;

namespace Otherwild.Sim.Campaigns;

/// <summary>
/// Where saves are written (P3d). A path is one of <see cref="CampaignSlots"/>', relative to the save folder, with
/// <c>/</c> between its parts: the host decides where that folder is (Godot puts it under its user folder; tests keep
/// the files in memory), so the sim never names a place on disk.
/// </summary>
public interface ISaveFiles
{
    /// <summary>The file's bytes, or null if there's no such file.</summary>
    byte[]? Read(string path);

    /// <summary>Writes the whole file. If the write fails, the file as it was before must still be there.</summary>
    void Write(string path, byte[] data);

    /// <summary>Removes the file, if there is one.</summary>
    void Delete(string path);

    /// <summary>When the file was last written, in seconds since 1970 (UTC), or null if there's no such file.</summary>
    long? WrittenAt(string path);
}

/// <summary>What a save slot holds.</summary>
public enum SlotState
{
    Empty,
    Kept,

    /// <summary>A file is there but this build can't read it (another format, or damaged).</summary>
    Unreadable,
}

/// <summary>One slot as the slot picker shows it.</summary>
/// <param name="SavedAt">When its campaign was last saved (seconds since 1970, UTC).</param>
/// <param name="Problem">For an unreadable slot, why.</param>
public sealed record SlotSummary(int Slot, SlotState State, CampaignHeader? Header, long? SavedAt, bool HasQuickSave, string? Problem)
{
    /// <summary>
    /// Whether there's a game to go back to: a survivor on the island, or an end whose intermission is still to pass.
    /// A campaign waiting for its next survivor can't continue until arrivals exist (P7d).
    /// </summary>
    public bool CanContinue => State == SlotState.Kept
        && Header!.Phase is CampaignPhase.Exploring or CampaignPhase.Ended or CampaignPhase.Intermission;
}

/// <summary>
/// The saves (P3d): the profile, a campaign in each of the three slots, and an easy campaign's save-anywhere save.
/// Everything the front menu, the slot picker and the play scene do with files goes through here, so it's tested
/// without Godot.
/// <para>
/// Saves happen on quit, on falling asleep and at a run's end, in every campaign. An easy or unlimited campaign also
/// has one save-anywhere save, which can be loaded only while its survivor lives: a run's end clears it, and a death
/// stays final.
/// </para>
/// </summary>
public sealed class CampaignStore
{
    private readonly ISaveFiles _files;

    public CampaignStore(ISaveFiles files)
    {
        ArgumentNullException.ThrowIfNull(files);
        _files = files;
    }

    // ---------- the profile ----------

    /// <summary>
    /// The saved profile, or a new one if there's none. A profile that can't be read is kept aside, as
    /// <c>profile.json.gz.unreadable</c>, never written over, and a new one is started; the problem says so.
    /// </summary>
    public (PlayerProfile Profile, string? Problem) LoadProfile()
    {
        if (_files.Read(CampaignSlots.ProfilePath) is not { } data)
            return (new PlayerProfile(), null);
        try
        {
            return (PlayerProfile.Read(data), null);
        }
        catch (SnapshotRefusedException e)
        {
            _files.Write(CampaignSlots.ProfilePath + ".unreadable", data);
            _files.Delete(CampaignSlots.ProfilePath);
            return (new PlayerProfile(), $"The profile couldn't be read ({e.Message}). It was kept aside and a new one started.");
        }
    }

    public void SaveProfile(PlayerProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        _files.Write(CampaignSlots.ProfilePath, profile.Save());
    }

    // ---------- the slots ----------

    /// <summary>The three slots, in order.</summary>
    public IReadOnlyList<SlotSummary> Slots() =>
        Enumerable.Range(1, IslandCampaign.SlotCount).Select(Summary).ToList();

    private SlotSummary Summary(int slot)
    {
        string path = CampaignSlots.PathOf(slot);
        bool quick = _files.Read(CampaignSlots.QuickPathOf(slot)) is not null;
        if (_files.Read(path) is not { } data)
            return new SlotSummary(slot, SlotState.Empty, null, null, quick, null);
        try
        {
            CampaignFile file = CampaignSave.Read(data);
            if (file.Campaign.Slot != slot)
                return new SlotSummary(slot, SlotState.Unreadable, null, _files.WrittenAt(path), quick,
                    $"It holds slot {file.Campaign.Slot}'s campaign.");
            return new SlotSummary(slot, SlotState.Kept, file.Header, _files.WrittenAt(path), quick, null);
        }
        catch (SnapshotRefusedException e)
        {
            return new SlotSummary(slot, SlotState.Unreadable, null, _files.WrittenAt(path), quick, e.Message);
        }
    }

    /// <summary>The slot "Continue" goes back to: the one saved most recently that has a game to go back to.</summary>
    public SlotSummary? MostRecent() => Slots().Where(s => s.CanContinue)
        .OrderByDescending(s => s.SavedAt ?? 0).ThenBy(s => s.Slot).FirstOrDefault();

    /// <summary>Why a new campaign on this island can't go in this slot, or null if it can (each slot keeps its own seed).</summary>
    public string? WhyNot(int slot, IslandParams island) => CampaignSlots.WhyNot(slot, island,
        Slots().Where(s => s.Header is not null).Select(s => s.Header!));

    /// <summary>
    /// A new campaign for a slot, named by the profile (save the profile after). Whatever the slot held is replaced
    /// when the new campaign is first saved; its save-anywhere save goes now.
    /// </summary>
    public IslandCampaign NewCampaign(int slot, IslandParams island, CampaignDifficulty difficulty, PlayerProfile profile)
    {
        ArgumentNullException.ThrowIfNull(island);
        ArgumentNullException.ThrowIfNull(profile);
        if (WhyNot(slot, island) is { } why)
            throw new InvalidOperationException(why);
        _files.Delete(CampaignSlots.QuickPathOf(slot));
        return IslandCampaign.New(slot, profile.NewCampaignId(), island, difficulty);
    }

    /// <summary>Reads the campaign in a slot. Throws <see cref="SnapshotRefusedException"/> if it can't be read.</summary>
    public CampaignFile Open(int slot) => CampaignSave.Read(_files.Read(CampaignSlots.PathOf(slot))
        ?? throw new InvalidOperationException($"Slot {slot} is empty."));

    /// <summary>Saves a campaign, with its world, in its slot. Call it between turns.</summary>
    public void Save(IslandCampaign campaign)
    {
        ArgumentNullException.ThrowIfNull(campaign);
        _files.Write(CampaignSlots.PathOf(campaign.Slot), CampaignSave.Save(campaign));
    }

    /// <summary>Empties a slot: its campaign and its save-anywhere save.</summary>
    public void Delete(int slot)
    {
        _files.Delete(CampaignSlots.QuickPathOf(slot));
        _files.Delete(CampaignSlots.PathOf(slot));
    }

    /// <summary>
    /// A run has ended: the save-anywhere save goes (the end stands), the profile is paid what the campaign's runs
    /// earned (once each) and saved, and the campaign is saved. Also safe to call again.
    /// </summary>
    public IReadOnlyList<WalletResult> EndOfRun(IslandCampaign campaign, PlayerProfile profile)
    {
        ArgumentNullException.ThrowIfNull(campaign);
        ArgumentNullException.ThrowIfNull(profile);
        if (campaign.Phase is CampaignPhase.New or CampaignPhase.Exploring)
            throw new InvalidOperationException("The run hasn't ended.");
        _files.Delete(CampaignSlots.QuickPathOf(campaign.Slot));
        IReadOnlyList<WalletResult> paid = Settle(campaign, profile);
        Save(campaign);
        return paid;
    }

    /// <summary>Offers the profile what the campaign's runs earned and saves the profile: after every load, and at a run's end.</summary>
    public IReadOnlyList<WalletResult> Settle(IslandCampaign campaign, PlayerProfile profile)
    {
        IReadOnlyList<WalletResult> paid = campaign.SettleWith(profile);
        if (paid.Any(r => r.Outcome == WalletOutcome.Applied))
            SaveProfile(profile);
        return paid;
    }

    // ---------- the save-anywhere save ----------

    /// <summary>Whether this campaign can be saved or loaded anywhere now: an easy or unlimited one, with its survivor alive.</summary>
    public static bool QuickSlotOpen(IslandCampaign campaign) =>
        DifficultyRules.HasQuickSlot(campaign.Difficulty) && campaign.Phase == CampaignPhase.Exploring;

    /// <summary>Whether the slot has a save-anywhere save.</summary>
    public bool HasQuick(int slot) => _files.Read(CampaignSlots.QuickPathOf(slot)) is not null;

    /// <summary>Saves the game in the campaign's save-anywhere slot, replacing what was there.</summary>
    public void SaveQuick(IslandCampaign campaign)
    {
        ArgumentNullException.ThrowIfNull(campaign);
        if (!QuickSlotOpen(campaign))
            throw new InvalidOperationException(DifficultyRules.HasQuickSlot(campaign.Difficulty)
                ? "The run has ended: there's nothing to save anywhere now."
                : $"A {campaign.Difficulty} campaign saves on quit and on sleep only.");
        _files.Write(CampaignSlots.QuickPathOf(campaign.Slot), CampaignSave.Save(campaign));
    }

    /// <summary>
    /// Reads the campaign's save-anywhere save, to put back in place of the game being played. Only while that game's
    /// survivor lives, and only a save of the same campaign.
    /// </summary>
    public CampaignFile OpenQuick(IslandCampaign current)
    {
        ArgumentNullException.ThrowIfNull(current);
        if (!QuickSlotOpen(current))
            throw new InvalidOperationException("The save-anywhere save loads only in an easy campaign while its survivor lives.");
        byte[] data = _files.Read(CampaignSlots.QuickPathOf(current.Slot))
            ?? throw new InvalidOperationException("There's no save-anywhere save yet.");
        CampaignFile file = CampaignSave.Read(data);
        if (file.Campaign.Id != current.Id || file.Campaign.Phase != CampaignPhase.Exploring)
            throw new SnapshotRefusedException("The save-anywhere save is of another campaign or another run.");
        return file;
    }
}
