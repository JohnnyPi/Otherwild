#nullable enable
using System;
using BlueHarvest.Game.Saves;
using BlueHarvest.Game.Ui;
using BlueHarvest.Sim.Core;
using BlueHarvest.Sim.Campaigns;
using Godot;

namespace BlueHarvest.Game.Island;

/// <summary>
/// The slot picker (P3d): the three campaign slots, each with what it keeps. Continue goes back to a slot's game;
/// New campaign (or Start over, pressed twice) picks a difficulty and an island in the generator, and the walk there
/// starts the campaign; Delete (pressed twice) empties a slot. A slot being started over keeps its old campaign
/// until the new one's first save.
/// </summary>
public partial class CampaignSlotsPanel : PanelContainer
{
    private const string IslandScene = "res://IslandExplorer.tscn";
    private const string PlayScene = "res://Main.tscn";

    private static readonly CampaignDifficulty[] Difficulties = Enum.GetValues<CampaignDifficulty>();

    private VBoxContainer _rows = null!;
    private OptionButton _difficulty = null!;
    private Label _note = null!;

    /// <summary>A slot and what its next press would do ("replace" or "delete"), waiting for the second press.</summary>
    private (int Slot, string What)? _confirm;

    /// <summary>Back pressed: the menu shows itself again.</summary>
    public event Action? Closed;

    public override void _Ready()
    {
        CustomMinimumSize = new Vector2(640, 0);
        AddThemeStyleboxOverride("panel", HudTheme.Box(HudTheme.Panel, HudTheme.Line, 4, 24));
        var column = HudTheme.Column(10);
        AddChild(column);

        var title = HudTheme.Heading("Campaigns");
        title.AddThemeColorOverride("font_color", HudTheme.Amber);
        column.AddChild(title);
        column.AddChild(HudTheme.Text("Each slot keeps one island, through every survivor who comes to it. Games save when you quit (F10) and when you fall asleep.",
            HudTheme.SmallSize, HudTheme.Muted));

        var choose = new HBoxContainer();
        column.AddChild(choose);
        choose.AddChild(HudTheme.Text("Difficulty for a new campaign:", HudTheme.SmallSize));
        _difficulty = new OptionButton
        {
            TooltipText = "Easy and Unlimited campaigns can also save anywhere (F5) and load that save (F8) while the survivor lives.",
        };
        foreach (CampaignDifficulty d in Difficulties)
            _difficulty.AddItem(d.ToString());
        _difficulty.Selected = Array.IndexOf(Difficulties, CampaignDifficulty.Normal);
        choose.AddChild(_difficulty);

        _rows = HudTheme.Column(8);
        column.AddChild(_rows);
        _note = HudTheme.Text("", HudTheme.SmallSize, HudTheme.Caution);
        _note.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        column.AddChild(_note);

        Button back = HudTheme.PlainButton("Back  (Esc)");
        back.Pressed += () => Closed?.Invoke();
        column.AddChild(back);
        Rebuild();
    }

    /// <summary>Reads the slots again and redraws them.</summary>
    public void Rebuild()
    {
        foreach (Node child in _rows.GetChildren())
        {
            _rows.RemoveChild(child);
            child.QueueFree();
        }
        foreach (SlotSummary slot in GameSaves.Store.Slots())
            _rows.AddChild(Row(slot));
    }

    private Control Row(SlotSummary slot)
    {
        var box = new PanelContainer();
        box.AddThemeStyleboxOverride("panel", HudTheme.Box(HudTheme.Raised, HudTheme.Line, 3, 10));
        var column = HudTheme.Column(6);
        box.AddChild(column);

        Label text = HudTheme.Text(Describe(slot), HudTheme.TextSize, slot.State == SlotState.Unreadable ? HudTheme.Danger : HudTheme.Ink);
        text.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        column.AddChild(text);

        var buttons = new HBoxContainer();
        buttons.AddThemeConstantOverride("separation", 8);
        column.AddChild(buttons);
        if (slot.CanContinue)
            AddButton(buttons, "Continue", () =>
            {
                IslandLaunch.Resume(slot.Slot);
                GetTree().ChangeSceneToFile(PlayScene);
            });
        if (slot.State == SlotState.Empty)
            AddButton(buttons, "New campaign", () => StartNew(slot.Slot));
        else
        {
            AddButton(buttons, Waiting(slot.Slot, "replace") ? "Press again to start over" : "Start over", () =>
            {
                if (Waiting(slot.Slot, "replace"))
                    StartNew(slot.Slot);
                else
                    Ask(slot.Slot, "replace", $"Start over in slot {slot.Slot}? Its campaign is replaced once the new one is first saved.");
            });
            AddButton(buttons, Waiting(slot.Slot, "delete") ? "Press again to delete" : "Delete", () =>
            {
                if (!Waiting(slot.Slot, "delete"))
                {
                    Ask(slot.Slot, "delete", $"Delete slot {slot.Slot}'s campaign? This can't be undone.");
                    return;
                }
                GameSaves.Store.Delete(slot.Slot);
                _confirm = null;
                _note.Text = $"Slot {slot.Slot} is empty.";
                Rebuild();
            });
        }
        return box;
    }

    private static string Describe(SlotSummary slot)
    {
        if (slot.State == SlotState.Empty)
            return $"Slot {slot.Slot}: empty";
        if (slot.State == SlotState.Unreadable || slot.Header is not { } h)
            return $"Slot {slot.Slot}: can't be read. {slot.Problem}";
        string phase = h.Phase switch
        {
            CampaignPhase.Exploring => "a survivor is on the island",
            CampaignPhase.Ended => "the run has ended; its days are still to pass",
            CampaignPhase.Intermission => "the days between survivors are passing",
            CampaignPhase.AwaitingArrival => "waiting for the next survivor (arrivals come in a later build)",
            _ => "not started",
        };
        string survivors = h.Expeditions == 1 ? "1 survivor" : $"{h.Expeditions} survivors";
        string quick = slot.HasQuickSave ? "; saved anywhere too" : "";
        return $"Slot {slot.Slot}: island {h.Seed} ({h.Scale:0}%), {h.Difficulty}. {survivors}, {Ticks.Format(h.Tick)} in: {phase}{quick}.";
    }

    private void StartNew(int slot)
    {
        CampaignDifficulty difficulty = Difficulties[Math.Max(0, _difficulty.Selected)];
        IslandLaunch.ChooseIslandFor(slot, difficulty);
        GetTree().ChangeSceneToFile(IslandScene);
    }

    private bool Waiting(int slot, string what) => _confirm is { } c && c.Slot == slot && c.What == what;

    private void Ask(int slot, string what, string question)
    {
        _confirm = (slot, what);
        _note.Text = question;
        Rebuild();
    }

    private static void AddButton(Container parent, string text, Action onPressed)
    {
        var button = new Button { Text = text, CustomMinimumSize = new Vector2(0, 34) };
        button.AddThemeFontSizeOverride("font_size", HudTheme.SmallSize);
        button.Pressed += onPressed;
        parent.AddChild(button);
    }
}
