#nullable enable
using BlueHarvest.Game.ContentIntegration;
using BlueHarvest.Game.Saves;
using BlueHarvest.Game.Ui;
using BlueHarvest.Sim.Campaigns;
using BlueHarvest.Sim.Core;
using Godot;

namespace BlueHarvest.Game.Island;

/// <summary>
/// The first screen: continue the latest campaign, pick a campaign slot, play the testbed, or open the island generator
/// for an unsaved walk. Esc quits (or closes the slot picker).
/// </summary>
public partial class FrontMenu : Control
{
    public const string MenuScene = "res://FrontMenu.tscn";
    private const string TestbedScene = "res://Main.tscn";
    private const string IslandScene = "res://IslandExplorer.tscn";

    private Control _menu = null!;
    private CampaignSlotsPanel _slots = null!;

    public override void _Ready()
    {
        RenderingServer.SetDefaultClearColor(new Color(0.02f, 0.02f, 0.03f));
        var font = GameFont.Load();
        Theme = HudTheme.Build(font);
        IslandLaunch.Clear(); // whatever a scene had asked for, the menu starts afresh

        var center = new CenterContainer { AnchorRight = 1f, AnchorBottom = 1f };
        AddChild(center);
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
        var sub = HudTheme.Text("Blue Harvest build", HudTheme.SmallSize, HudTheme.Muted);
        sub.HorizontalAlignment = HorizontalAlignment.Center;
        column.AddChild(sub);
        // The content packs load here, once per run (nothing reads them yet); the line says whether they did.
        var content = HudTheme.Text(GameContent.Summary, HudTheme.SmallSize, GameContent.Healthy ? HudTheme.Muted : HudTheme.Danger);
        content.HorizontalAlignment = HorizontalAlignment.Center;
        content.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        content.TooltipText = GameContent.Registry?.Fingerprint ?? "See the Output panel for the content diagnostics.";
        content.MouseFilter = MouseFilterEnum.Pass;
        column.AddChild(content);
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
            first = AddButton(column, $"Continue: slot {recent.Slot}, island {latest.Seed}",
                $"{latest.Difficulty}, {Ticks.Format(latest.Tick)} in", () =>
                {
                    IslandLaunch.Resume(recent.Slot);
                    GetTree().ChangeSceneToFile(TestbedScene);
                });
        Button campaigns = AddButton(column, "Campaigns", "Three slots, each keeping one island", () =>
        {
            _menu.Visible = false;
            _slots.Visible = true;
        });
        first ??= campaigns;
        AddButton(column, "Play the testbed", "The T-Rex fence-breach map", () =>
        {
            IslandLaunch.PlayTestbed();
            GetTree().ChangeSceneToFile(TestbedScene);
        });
        AddButton(column, "Island generator", "Generate an island and look around it; a walk from here isn't saved",
            () => GetTree().ChangeSceneToFile(IslandScene));
        AddButton(column, "Quit", "", () => GetTree().Quit());
        first.GrabFocus();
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
        if (_slots.Visible)
            GetTree().ReloadCurrentScene();
        else
            GetTree().Quit();
    }
}
