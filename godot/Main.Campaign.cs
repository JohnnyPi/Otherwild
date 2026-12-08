#nullable enable
using System;
using System.IO;
using Otherwild.Game.Saves;
using Otherwild.Sim;
using Otherwild.Sim.Actors;
using Otherwild.Sim.Campaigns;
using Otherwild.Sim.Snapshots;
using Otherwild.Sim.World.Generation;
using Godot;

namespace Otherwild.Game;

/// <summary>
/// Campaigns in the play scene (P3d). A new campaign starts where the explorer's walk lands; Continue puts a slot's
/// save back. The game saves when you quit (F10 or closing the window), when you fall asleep and when the run ends.
/// An easy or unlimited campaign also saves anywhere with F5 and loads that save with F8, while the survivor lives.
/// When the run ends, Enter lets the intermission's days pass (a day a frame), and the island then waits for its next
/// survivor. Saving always happens between turns, never inside one.
/// </summary>
public partial class Main
{
    /// <summary>The campaign being played, or null for the testbed and the generator's unsaved walk.</summary>
    private IslandCampaign? _campaign;

    /// <summary>The game was put back from a save: the survivor's needs are the saved ones, not new.</summary>
    private bool _resumed;

    /// <summary>Why the game should be saved at the next frame, between turns; null if it needn't be.</summary>
    private string? _saveDue;

    /// <summary>The intermission's days are passing, a day a frame.</summary>
    private bool _passingDays;

    /// <summary>The end screen's account of the run, without the line saying what to press.</summary>
    private string _endAccount = "";

    /// <summary>Starts a new campaign in its slot, on the island the explorer chose, where its walk landed.</summary>
    private void StartCampaign(IslandWorld world, IslandChunker chunker, int slot, CampaignDifficulty difficulty)
    {
        IslandCampaign campaign = GameSaves.Store.NewCampaign(slot, world.Params, difficulty, GameSaves.Profile);
        var start = new IslandStart(Island.IslandLaunch.X, Island.IslandLaunch.Y, Seed, IslandStartHour);
        campaign.StartExpedition(NewSession(), world, chunker, start, _player);
        _island = _session.Island;
        _campaign = campaign;
        GameSaves.SaveProfile(); // it named the campaign
        Island.IslandLaunch.Resume(slot); // reloading this scene now continues the campaign rather than starting another
        _saveDue = "the start"; // at the first frame, once the survivor's needs are set
        Say($"Campaign slot {slot}, {difficulty}: island {world.Params.Seed}. {SavingHint()}");
    }

    /// <summary>Puts a slot's campaign back (or its save-anywhere save). False, with a message, if it can't be.</summary>
    private bool TryResume(int slot, bool quick)
    {
        try
        {
            CampaignStore store = GameSaves.Store;
            CampaignFile file = store.Open(slot);
            if (quick)
                file = store.OpenQuick(file.Campaign);
            WorldSession session = NewSession();
            if (file.Refusal(session.Content) is { } why)
                throw new SnapshotRefusedException(why);
            IslandParams island = file.Campaign.Island;
            IslandWorld world = Island.IslandLaunch.World is { } kept && kept.Params == island ? kept : IslandWorld.Generate(island);
            file.Restore(session, world, Island.IslandLaunch.ChunkerFor(world), _player);
            _island = _session.Island;
            _campaign = file.Campaign;
            _resumed = true;
            store.Settle(_campaign, GameSaves.Profile);
            Island.IslandLaunch.Resume(slot); // a reload continues the campaign, not the save-anywhere save again
            Say(quick
                ? "Back to where you saved (F8)."
                : $"Campaign slot {slot}, {_campaign.Difficulty}: island {island.Seed}. {SavingHint()}");
            return true;
        }
        catch (Exception e) when (e is SnapshotRefusedException or InvalidOperationException or IOException)
        {
            GD.PushError($"Could not continue slot {slot}: {e}");
            _island = null;
            _campaign = null;
            _resumed = false;
            _player = new PlayerController();
            Island.IslandLaunch.Clear();
            string hint = e.Message.Contains("other content packs", StringComparison.Ordinal)
                ? " Mods on the menu can load the packs it was made with, in the same order."
                : "";
            Say($"Could not continue slot {slot} ({e.Message}); loading the testbed.{hint}");
            return false;
        }
    }

    private string SavingHint() => _campaign is { } c && DifficultyRules.HasQuickSlot(c.Difficulty)
        ? "It saves when you quit (F10) or fall asleep; F5 saves here, F8 goes back to that save."
        : "It saves when you quit (F10) or fall asleep.";

    /// <summary>Saves the campaign now, if there is one. Only between turns.</summary>
    private void SaveNow(string why)
    {
        _saveDue = null;
        if (_campaign is null)
            return;
        try
        {
            GameSaves.Store.Save(_campaign);
            Say($"Saved ({why}).", quiet: true);
        }
        catch (Exception e)
        {
            GD.PushError($"Could not save: {e}");
            Say($"Could not save: {e.Message}");
        }
    }

    /// <summary>At the start of a frame: the save a turn asked for, and the intermission's next day.</summary>
    private void CampaignFrame()
    {
        if (_saveDue is { } why)
            SaveNow(why);
        if (_passingDays)
            PassADay();
    }

    /// <summary>The survivor fell asleep: save once the turn is over.</summary>
    private void SaveOnSleep()
    {
        if (_campaign is { Phase: CampaignPhase.Exploring })
            _saveDue = "asleep";
    }

    /// <summary>F5: save anywhere (easy and unlimited campaigns, while the survivor lives).</summary>
    private void QuickSave()
    {
        if (QuickRefusal() is { } why)
        {
            Say(why);
            return;
        }
        try
        {
            GameSaves.Store.SaveQuick(_campaign!);
            Say("Saved here. F8 comes back to this moment.");
        }
        catch (Exception e)
        {
            GD.PushError($"Could not save here: {e}");
            Say($"Could not save here: {e.Message}");
        }
    }

    /// <summary>F8: back to the save-anywhere save, in place of this game.</summary>
    private void QuickLoad()
    {
        if (QuickRefusal() is { } why)
        {
            Say(why);
            return;
        }
        if (!GameSaves.Store.HasQuick(_campaign!.Slot))
        {
            Say("Nothing is saved here yet: F5 saves.");
            return;
        }
        Island.IslandLaunch.Resume(_campaign.Slot, quick: true);
        GetTree().ReloadCurrentScene();
    }

    private string? QuickRefusal()
    {
        if (_campaign is null)
            return "Only a campaign saves; start one from Campaigns on the menu.";
        if (!DifficultyRules.HasQuickSlot(_campaign.Difficulty))
            return $"A {_campaign.Difficulty} campaign saves when you quit (F10) or fall asleep.";
        if (!CampaignStore.QuickSlotOpen(_campaign))
            return "The run is over; that stands.";
        return null;
    }

    // ---------- the run's end and the days after ----------

    /// <summary>The run has ended (the end screen is up): save it, pay the profile, and say what comes next.</summary>
    private void OnRunEnded()
    {
        if (_campaign is null)
            return;
        try
        {
            GameSaves.Store.EndOfRun(_campaign, GameSaves.Profile);
        }
        catch (Exception e)
        {
            GD.PushError($"Could not save the run's end: {e}");
            Say($"Could not save the run's end: {e.Message}");
        }
    }

    /// <summary>What the end screen says to press: the testbed's line, or the campaign's.</summary>
    private string EndPrompt(string testbed) => _campaign is null ? testbed : CampaignPrompt();

    private string CampaignPrompt()
    {
        IslandCampaign c = _campaign!;
        switch (c.Phase)
        {
            case CampaignPhase.Ended:
                return $"Enter: let the {IntermissionRules.BaseDays(c.Last!.Outcome)} days pass    F10: the menu (it's saved)";
            case CampaignPhase.Intermission:
                IntermissionState days = c.Intermission!;
                int done = days.HoursPassed / 24;
                return _passingDays
                    ? $"Day {Math.Min(done + 1, days.Days)} of {days.Days}…"
                    : $"Enter: let the other {days.Days - done} days pass    F10: the menu (it's saved)";
            case CampaignPhase.AwaitingArrival:
                return $"{c.Intermissions[^1].Days} days have passed. The island waits for its next survivor;\n"
                    + "arrivals come in a later build.    F10: the menu";
            default:
                return "";
        }
    }

    /// <summary>Enter on the end screen: the intermission begins, or carries on.</summary>
    private void PassTheDays()
    {
        if (_campaign is null || _passingDays)
            return;
        try
        {
            if (_campaign.Phase == CampaignPhase.Ended)
                _campaign.BeginIntermission();
            _passingDays = _campaign.Phase == CampaignPhase.Intermission;
        }
        catch (Exception e)
        {
            GD.PushError($"Could not begin the intermission: {e}");
            Say($"Could not begin the intermission: {e.Message}");
        }
        UpdateEndPrompt();
    }

    private void PassADay()
    {
        bool over = _campaign!.AdvanceIntermission(maxHours: 24);
        if (over)
        {
            _passingDays = false;
            SaveNow("the days passed");
        }
        Refresh(snapCamera: false);
        UpdateEndPrompt();
    }

    private void UpdateEndPrompt()
    {
        if (_deathScreen.Visible)
            _deathText.Text = _endAccount + EndPrompt("");
    }

    /// <summary>Closing the window saves the campaign first.</summary>
    public override void _Notification(int what)
    {
        if (what == NotificationWMCloseRequest && !_noContent)
            SaveNow("quit");
    }
}
