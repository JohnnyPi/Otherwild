#nullable enable
using System;
using Otherwild.Game.Saves;
using Otherwild.Game.Ui;
using Otherwild.Sim.Core;
using Otherwild.Sim.Campaigns;
using Godot;

namespace Otherwild.Game.Island;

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

    /// <summary>The panel's width; wrapped text inside is given fixed widths, since a wrapping label asks for none.</summary>
    private const float Width = 760f;

    private const float TextWidth = Width - 48f;

    public override void _Ready()
    {
        CustomMinimumSize = new Vector2(Width, 0);
        AddThemeStyleboxOverride("panel", HudTheme.Box(HudTheme.Panel, HudTheme.Line, 4, 24));
        var column = HudTheme.Column(14);
        AddChild(column);

        var title = new Label { Text = "CAMPAIGNS" };
        title.AddThemeFontSizeOverride("font_size", 22);
        title.AddThemeColorOverride("font_color", HudTheme.Amber);
        column.AddChild(title);
        column.AddChild(Wrapped("Each slot keeps one island, through every survivor who comes to it. A campaign saves when you quit (F10) and when you fall asleep.",
            HudTheme.SmallSize, HudTheme.Muted, TextWidth));

        // the difficulty for a new campaign: a label that doesn't wrap, and the choice beside it
        var choose = new HBoxContainer();
        choose.AddThemeConstantOverride("separation", 12);
        column.AddChild(choose);
        var chooseLabel = new Label { Text = "Difficulty for a new campaign", VerticalAlignment = VerticalAlignment.Center };
        chooseLabel.AddThemeFontSizeOverride("font_size", HudTheme.TextSize);
        choose.AddChild(chooseLabel);
        _difficulty = new OptionButton { CustomMinimumSize = new Vector2(170, 34) };
        foreach (CampaignDifficulty d in Difficulties)
            _difficulty.AddItem(d.ToString());
        _difficulty.Selected = Array.IndexOf(Difficulties, CampaignDifficulty.Normal);
        choose.AddChild(_difficulty);
        column.AddChild(Wrapped("Easy and Unlimited campaigns can also save anywhere (F5) and go back to that save (F8) while the survivor lives.",
            HudTheme.SmallSize, HudTheme.Muted, TextWidth));

        _rows = HudTheme.Column(10);
        column.AddChild(_rows);
        _note = Wrapped("", HudTheme.SmallSize, HudTheme.Caution, TextWidth);
        column.AddChild(_note);

        Button back = HudTheme.PlainButton("Back  (Esc)");
        back.CustomMinimumSize = new Vector2(140, 34);
        back.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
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

    /// <summary>One slot as a card: its number, what it keeps, and what can be done with it.</summary>
    private Control Row(SlotSummary slot)
    {
        Color edge = slot.State switch
        {
            SlotState.Kept => HudTheme.Muted,
            SlotState.Unreadable => HudTheme.Danger,
            _ => HudTheme.Line,
        };
        var card = new PanelContainer { CustomMinimumSize = new Vector2(TextWidth, 84) };
        card.AddThemeStyleboxOverride("panel", HudTheme.Box(HudTheme.Raised, edge, 4, 12));

        var line = new HBoxContainer();
        line.AddThemeConstantOverride("separation", 16);
        card.AddChild(line);

        var number = new Label
        {
            Text = slot.Slot.ToString(System.Globalization.CultureInfo.InvariantCulture),
            CustomMinimumSize = new Vector2(36, 0),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        number.AddThemeFontSizeOverride("font_size", 30);
        number.AddThemeColorOverride("font_color", slot.State == SlotState.Empty ? HudTheme.Muted : HudTheme.Amber);
        line.AddChild(number);

        // what the slot keeps: a headline and a line of detail, given a width so they wrap rather than vanish
        const float textWidth = TextWidth - 24 - 36 - 16 - 16 - 230;
        var words = HudTheme.Column(4);
        words.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        words.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        line.AddChild(words);
        (string headline, string detail) = Describe(slot);
        Label head = Wrapped(headline, HudTheme.TextSize + 2, slot.State == SlotState.Unreadable ? HudTheme.Danger : HudTheme.Ink, textWidth);
        words.AddChild(head);
        if (detail.Length > 0)
            words.AddChild(Wrapped(detail, HudTheme.SmallSize, HudTheme.Muted, textWidth));

        var buttons = new VBoxContainer { CustomMinimumSize = new Vector2(230, 0), SizeFlagsVertical = SizeFlags.ShrinkCenter };
        buttons.AddThemeConstantOverride("separation", 6);
        line.AddChild(buttons);
        if (slot.CanContinue)
            AddButton(buttons, "Continue", () =>
            {
                IslandLaunch.Resume(slot.Slot);
                GetTree().ChangeSceneToFile(PlayScene);
            });
        if (slot.State == SlotState.Empty)
        {
            AddButton(buttons, "New campaign", () => StartNew(slot.Slot));
            return card;
        }
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 6);
        buttons.AddChild(row);
        AddButton(row, Waiting(slot.Slot, "replace") ? "Again to start over" : "Start over", () =>
        {
            if (Waiting(slot.Slot, "replace"))
                StartNew(slot.Slot);
            else
                Ask(slot.Slot, "replace", $"Start over in slot {slot.Slot}? Its campaign is replaced once the new one is first saved. Press again to go ahead.");
        });
        AddButton(row, Waiting(slot.Slot, "delete") ? "Again to delete" : "Delete", () =>
        {
            if (!Waiting(slot.Slot, "delete"))
            {
                Ask(slot.Slot, "delete", $"Delete slot {slot.Slot}'s campaign? This can't be undone. Press again to delete.");
                return;
            }
            GameSaves.Store.Delete(slot.Slot);
            _confirm = null;
            _note.Text = $"Slot {slot.Slot} is empty.";
            Rebuild();
        });
        return card;
    }

    /// <summary>A wrapping label with a set width (a wrapping label in a container otherwise shrinks to nothing).</summary>
    private static Label Wrapped(string text, int size, Color color, float width)
    {
        Label label = HudTheme.Text(text, size, color);
        label.CustomMinimumSize = new Vector2(width, 0);
        return label;
    }

    /// <summary>The card's headline and its line of detail.</summary>
    private static (string Headline, string Detail) Describe(SlotSummary slot)
    {
        if (slot.State == SlotState.Empty)
            return ("Empty", "");
        if (slot.State == SlotState.Unreadable || slot.Header is not { } h)
            return ("Can't be read", slot.Problem ?? "");
        string phase = h.Phase switch
        {
            CampaignPhase.Exploring => "A survivor is on the island.",
            CampaignPhase.Ended => "The run has ended; its days are still to pass.",
            CampaignPhase.Intermission => "The days between survivors are passing.",
            CampaignPhase.AwaitingArrival => "Waiting for the next survivor (arrivals come in a later build).",
            _ => "Not started.",
        };
        string survivors = h.Expeditions == 1 ? "1 survivor" : $"{h.Expeditions} survivors";
        string quick = slot.HasQuickSave ? "  Saved anywhere too." : "";
        return ($"Crosswake Island  ·  seed {h.Seed}  ·  {h.Difficulty}", $"{h.Scale:0}% size, {survivors}, {Ticks.Format(h.Tick)} in. {phase}{quick}");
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
        var button = new Button { Text = text, CustomMinimumSize = new Vector2(112, 32), SizeFlagsHorizontal = SizeFlags.ExpandFill };
        button.AddThemeFontSizeOverride("font_size", HudTheme.SmallSize);
        button.Pressed += onPressed;
        parent.AddChild(button);
    }
}
