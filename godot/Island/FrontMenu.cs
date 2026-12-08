#nullable enable
using Otherwild.Content;
using Otherwild.Game.ContentIntegration;
using Otherwild.Game.Saves;
using Otherwild.Game.Ui;
using Otherwild.Sim.Campaigns;
using Otherwild.Sim.Core;
using Godot;

namespace Otherwild.Game.Island;

/// <summary>
/// The first screen: continue the latest campaign, pick a campaign slot, play the testbed, open the island generator
/// for an unsaved walk, or choose which mods load (M0). Esc quits (or closes the slot picker or the Mods screen).
/// </summary>
public partial class FrontMenu : Control
{
    public const string MenuScene = "res://FrontMenu.tscn";
    private const string TestbedScene = "res://Main.tscn";
    private const string IslandScene = "res://IslandExplorer.tscn";

    private Control _menu = null!;
    private CampaignSlotsPanel _slots = null!;
    private ModsPanel? _mods;
    private CenterContainer _center = null!;

    public override void _Ready()
    {
        RenderingServer.SetDefaultClearColor(new Color(0.02f, 0.02f, 0.03f));
        var font = GameFont.Load();
        Theme = HudTheme.Build(font);
        IslandLaunch.Clear(); // whatever a scene had asked for, the menu starts afresh

        var center = new CenterContainer { AnchorRight = 1f, AnchorBottom = 1f };
        AddChild(center);
        _center = center;
        var panel = new PanelContainer { CustomMinimumSize = new Vector2(420, 0) };
        panel.AddThemeStyleboxOverride("panel", HudTheme.Box(HudTheme.Panel, HudTheme.Line, 4, 24));
        center.AddChild(panel);
        _menu = panel;
        _slots = new CampaignSlotsPanel { Visible = false };
        _slots.Closed += () => GetTree().ReloadCurrentScene(); // back to the menu, with Continue read afresh
        center.AddChild(_slots);
        var column = HudTheme.Column(12);
        panel.AddChild(column);

        var title = new Label { Text = "OTHERWILD", HorizontalAlignment = HorizontalAlignment.Center };
        title.AddThemeFontSizeOverride("font_size", 28);
        title.AddThemeColorOverride("font_color", HudTheme.Amber);
        column.AddChild(title);
        var subtitle = HudTheme.Text("The Impossible Eden", HudTheme.TextSize, HudTheme.Ink);
        subtitle.HorizontalAlignment = HorizontalAlignment.Center;
        column.AddChild(subtitle);
        var sub = HudTheme.Text("Otherwild build", HudTheme.SmallSize, HudTheme.Muted);
        sub.HorizontalAlignment = HorizontalAlignment.Center;
        column.AddChild(sub);
        // The content packs load here, once per run (and again when the Mods screen applies an order); the line says
        // whether they did, and which mods are in.
        Color contentColor = !GameContent.Healthy ? HudTheme.Danger : !GameContent.ModsHealthy ? HudTheme.Caution : HudTheme.Muted;
        var content = HudTheme.Text(GameContent.Summary, HudTheme.SmallSize, contentColor);
        content.HorizontalAlignment = HorizontalAlignment.Center;
        content.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        content.TooltipText = GameContent.Registry?.Fingerprint ?? "See the Output panel for the content diagnostics.";
        content.MouseFilter = MouseFilterEnum.Pass;
        column.AddChild(content);
        // step 1.4: without the items there's nothing to play, so the play buttons are greyed out and the report shows why
        bool playable = GameContent.ItemsReady;
        if (!playable)
            column.AddChild(ContentReport());
        if (GameSaves.ProfileProblem is { } problem)
        {
            var warning = HudTheme.Text(problem, HudTheme.SmallSize, HudTheme.Danger);
            warning.HorizontalAlignment = HorizontalAlignment.Center;
            warning.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            column.AddChild(warning);
        }
        column.AddChild(new Control { CustomMinimumSize = new Vector2(0, 8) });

        Button? first = null;
        if (GameSaves.Store.MostRecent() is { Header: { } latest } recent)
            first = PlayButton(AddButton(column, $"Continue: slot {recent.Slot}, island {latest.Seed}",
                $"{latest.Difficulty}, {Ticks.Format(latest.Tick)} in", () =>
                {
                    IslandLaunch.Resume(recent.Slot);
                    GetTree().ChangeSceneToFile(TestbedScene);
                }), playable);
        Button campaigns = PlayButton(AddButton(column, "Campaigns", "Three slots, each keeping one island", () =>
        {
            _menu.Visible = false;
            _slots.Visible = true;
        }), playable);
        first ??= campaigns;
        PlayButton(AddButton(column, "Play the testbed", "The T-Rex fence-breach map", () =>
        {
            IslandLaunch.PlayTestbed();
            GetTree().ChangeSceneToFile(TestbedScene);
        }), playable);
        PlayButton(AddButton(column, "Island generator", "Generate an island and look around it; a walk from here isn't saved",
            () => GetTree().ChangeSceneToFile(IslandScene)), playable);
        Button mods = AddButton(column, $"Mods: {GameContent.ModsLine}", "Choose which mods load, and in what order, and see what each one changes", () =>
        {
            _menu.Visible = false;
            _mods = new ModsPanel();
            _mods.Closed += () => GetTree().ReloadCurrentScene(); // back to the menu, with the content line read afresh
            _center.AddChild(_mods);
        });
        AddButton(column, "Quit", "", () => GetTree().Quit());
        (playable ? first : mods).GrabFocus();
    }

    /// <summary>A button that starts play: greyed out, saying why, while the content's items aren't ready (step 1.4).</summary>
    private static Button PlayButton(Button button, bool playable)
    {
        if (!playable)
        {
            button.Disabled = true;
            button.TooltipText = "The content didn't load, so there's nothing to play: see the report above, or change the mods.";
        }
        return button;
    }

    /// <summary>The content load report, scrolling, for when the items aren't ready: what failed and in which pack.</summary>
    private static Control ContentReport()
    {
        string text = ModReportText.Write(GameContent.Report);
        if (GameContent.ItemsProblem is { } problem)
            text = $"The items aren't ready: {problem}\n\n{text}";
        var scroll = new ScrollContainer { CustomMinimumSize = new Vector2(0, 180) };
        var report = HudTheme.Text(text, HudTheme.SmallSize, HudTheme.Ink);
        report.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        report.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(report);
        return scroll;
    }

    private static Button AddButton(Container parent, string text, string hint, System.Action onPressed)
    {
        var button = new Button { Text = text, CustomMinimumSize = new Vector2(0, 40), TooltipText = hint };
        button.AddThemeFontSizeOverride("font_size", HudTheme.TextSize);
        button.Pressed += onPressed;
        parent.AddChild(button);
        return button;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is not InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape })
            return;
        if (_slots.Visible || _mods is not null)
            GetTree().ReloadCurrentScene();
        else
            GetTree().Quit();
    }
}
