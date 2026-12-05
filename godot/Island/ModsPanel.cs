#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Otherwild.Content;
using Otherwild.Game.ContentIntegration;
using Otherwild.Game.Ui;
using Otherwild.Sim.ContentIntegration;
using Godot;

namespace Otherwild.Game.Island;

/// <summary>
/// The Mods screen (M0): every pack found (the game's own, <c>user://mods</c>, and from the editor the repo's
/// content/mods), which are enabled and in what order, and a live preview of what that order would load: each pack's
/// status, what it adds and overrides, who overrides it, and why a mod is rejected. Nothing changes until Apply, which saves
/// <c>user://mods/load_order.yaml</c> and reloads the content; the menu then shows the new set.
/// </summary>
public partial class ModsPanel : PanelContainer
{
    private const float Width = 1060f;
    private const float ListWidth = 480f;
    private const float DetailWidth = Width - ListWidth - 64f;
    private const int MaxListedIds = 12;

    private PackCatalog _catalog = null!;
    private LoadOrder _saved = SimContent.DefaultOrder;
    private LoadOrder _draft = SimContent.DefaultOrder;
    private ModLoadReport _preview = null!;
    private string? _selected;

    private VBoxContainer _rows = null!;
    private Label _summary = null!;
    private RichTextLabel _details = null!;
    private Label _note = null!;
    private Button _apply = null!;
    private Button _revert = null!;

    /// <summary>Back pressed, or a new order applied: the menu shows itself again.</summary>
    public event Action? Closed;

    public override void _Ready()
    {
        CustomMinimumSize = new Vector2(Width, 0);
        AddThemeStyleboxOverride("panel", HudTheme.Box(HudTheme.Panel, HudTheme.Line, 4, 24));
        var column = HudTheme.Column(12);
        AddChild(column);

        var title = new Label { Text = "MODS" };
        title.AddThemeFontSizeOverride("font_size", 22);
        title.AddThemeColorOverride("font_color", HudTheme.Amber);
        column.AddChild(title);
        column.AddChild(Wrapped("Packs load from the top down. When two packs define the same thing, the one lower in the list wins. " +
            "A pack always loads after the packs it depends on, and a mod with errors is left out, with everything that depends on it. " +
            "Nothing changes until you press Apply. A campaign remembers the packs it was started with, and only continues with the same packs in the same order.",
            HudTheme.SmallSize, HudTheme.Muted, Width - 48f));

        var body = new HBoxContainer();
        body.AddThemeConstantOverride("separation", 16);
        column.AddChild(body);

        var left = HudTheme.Column(8);
        left.CustomMinimumSize = new Vector2(ListWidth, 0);
        left.SizeFlagsHorizontal = SizeFlags.Fill;
        body.AddChild(left);
        left.AddChild(HudTheme.Heading("Packs: tick to load, arrows to reorder"));
        var listScroll = new ScrollContainer
        {
            CustomMinimumSize = new Vector2(ListWidth, 400),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        left.AddChild(listScroll);
        _rows = HudTheme.Column(6);
        listScroll.AddChild(_rows);

        var right = HudTheme.Column(8);
        right.CustomMinimumSize = new Vector2(DetailWidth, 0);
        body.AddChild(right);
        right.AddChild(HudTheme.Heading("What this order loads"));
        _summary = Wrapped("", HudTheme.TextSize, HudTheme.Ink, DetailWidth);
        right.AddChild(_summary);
        var detailScroll = new ScrollContainer
        {
            CustomMinimumSize = new Vector2(DetailWidth, 360),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        right.AddChild(detailScroll);
        _details = HudTheme.Rich(HudTheme.SmallSize);
        _details.CustomMinimumSize = new Vector2(DetailWidth - 18f, 0);
        detailScroll.AddChild(_details);

        _note = Wrapped("", HudTheme.SmallSize, HudTheme.Caution, Width - 48f);
        column.AddChild(_note);

        var buttons = new HBoxContainer();
        buttons.AddThemeConstantOverride("separation", 10);
        column.AddChild(buttons);
        _apply = AddButton(buttons, "Apply", "Save this load order and load it now", Apply);
        _revert = AddButton(buttons, "Revert", "Go back to the saved load order", () =>
        {
            _draft = _saved;
            Refresh();
        });
        AddButton(buttons, "Rescan", "Look again for mods added, removed or changed", Rescan);
        AddButton(buttons, "Open mods folder", GameMods.ModsFolderOnDisk, GameMods.OpenModsFolder);
        AddButton(buttons, "Copy report", "Copy the full load report as text", () => DisplayServer.ClipboardSet(ModReportText.Write(_preview)));
        AddButton(buttons, "Back  (Esc)", "Back to the menu without applying", () => Closed?.Invoke());

        _saved = GameMods.ReadOrder(out string? problem);
        if (problem is not null)
            _note.Text = problem;
        _catalog = GameMods.Scan();
        _saved = WithRequired(_saved);
        _draft = _saved;
        Refresh();
    }

    // ---------- the model ----------

    private void Rescan()
    {
        _catalog = GameMods.Scan();
        Refresh();
    }

    /// <summary>The required packs at the front if the order leaves them out, as the loader would put them.</summary>
    private LoadOrder WithRequired(LoadOrder order) =>
        new(SimContent.RequiredPacks.Where(id => !order.IsEnabled(id) && _catalog.Find(id) is not null).Concat(order.Enabled));

    /// <summary>Loads the draft order (nothing is saved or applied) and redraws everything.</summary>
    private void Refresh()
    {
        _draft = WithRequired(_draft);
        _preview = ModSetLoader.Load(_catalog, _draft, SimContent.ModOptions);
        if (_selected is null || _preview.Find(_selected) is null)
            _selected = _draft.Enabled.LastOrDefault();
        bool changed = !_draft.SameAs(_saved);
        _apply.Disabled = !changed || !_preview.Succeeded;
        _revert.Disabled = !changed;
        _summary.Text = _preview.Summary + (changed ? "  (not applied yet)" : "");
        _summary.AddThemeColorOverride("font_color",
            !_preview.Succeeded ? HudTheme.Danger : _preview.Problems > 0 ? HudTheme.Caution : HudTheme.Safe);
        Redraw();
    }

    private void Redraw()
    {
        RebuildRows();
        _details.Text = Details();
    }

    /// <summary>After a row's own signal: wait for the frame, so the row isn't removed while it's handling the press.</summary>
    private void Later(Action change)
    {
        change();
        Callable.From(Refresh).CallDeferred();
    }

    private void Select(string id)
    {
        _selected = id;
        Callable.From(Redraw).CallDeferred();
    }

    private void Apply()
    {
        if (!_preview.Succeeded)
        {
            _note.Text = $"Nothing would load with this order, so it wasn't saved: {_preview.Failure}";
            return;
        }
        if (!GameMods.WriteOrder(_draft, out string? problem))
        {
            _note.Text = problem ?? "The load order couldn't be saved.";
            return;
        }
        _saved = _draft;
        GameContent.Reload();
        Closed?.Invoke();
    }

    // ---------- the list ----------

    private void RebuildRows()
    {
        foreach (Node child in _rows.GetChildren())
        {
            _rows.RemoveChild(child);
            child.QueueFree();
        }
        // the enabled packs in the order asked for, then the installed ones that are off, then what can't be used
        var listed = new List<PackReport>();
        foreach (string id in _draft.Enabled)
            if (_preview.Packs.FirstOrDefault(p => p.Id == id && p.Status != PackStatus.Unusable) is { } enabled)
                listed.Add(enabled);
        listed.AddRange(_preview.With(PackStatus.Disabled));
        listed.AddRange(_preview.With(PackStatus.Unusable));
        foreach (PackReport pack in listed)
            _rows.AddChild(Row(pack));
    }

    private Control Row(PackReport pack)
    {
        string id = pack.Id;
        bool usable = pack.Status != PackStatus.Unusable;
        bool enabled = usable && _draft.IsEnabled(id);
        bool selected = usable && id == _selected;
        var card = new PanelContainer { CustomMinimumSize = new Vector2(ListWidth - 18f, 0) };
        card.AddThemeStyleboxOverride("panel", HudTheme.Box(selected ? HudTheme.Raised : HudTheme.PanelSoft,
            selected ? HudTheme.Amber : StatusColor(pack) == HudTheme.Danger ? HudTheme.Danger : HudTheme.Line, 4, 8));
        var line = new HBoxContainer();
        line.AddThemeConstantOverride("separation", 8);
        card.AddChild(line);

        var check = new CheckBox
        {
            ButtonPressed = enabled,
            FocusMode = FocusModeEnum.None,
            Disabled = pack.Required || !usable,
            TooltipText = pack.Required ? "Always loaded: " + SimContent.ModOptions.RequiredReason
                : !usable ? "This folder can't be used as a pack"
                : enabled ? "Untick to stop loading it" : "Tick to load it (it goes to the bottom of the order)",
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
        };
        check.Toggled += on => Later(() => { _draft = _draft.WithEnabled(id, on); _selected = id; });
        line.AddChild(check);

        var words = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        words.AddThemeConstantOverride("separation", 0);
        line.AddChild(words);
        var name = new Button
        {
            Text = Title(pack),
            Flat = true,
            FocusMode = FocusModeEnum.None,
            Alignment = HorizontalAlignment.Left,
            ClipText = true,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            TooltipText = pack.Description.Length > 0 ? pack.Description : "Show what it adds and overrides",
            Disabled = !usable,
        };
        name.AddThemeFontSizeOverride("font_size", HudTheme.TextSize);
        name.Pressed += () => Select(id);
        words.AddChild(name);
        Label status = HudTheme.Text(StatusLine(pack), HudTheme.SmallSize, StatusColor(pack));
        status.CustomMinimumSize = new Vector2(ListWidth - 150f, 0);
        words.AddChild(status);

        if (enabled && !pack.Required)
        {
            var arrows = new VBoxContainer { SizeFlagsVertical = SizeFlags.ShrinkCenter };
            arrows.AddThemeConstantOverride("separation", 2);
            line.AddChild(arrows);
            int at = IndexOf(_draft, id);
            Button up = HudTheme.PlainButton("▲");
            up.TooltipText = "Load earlier (lose to the packs below it)";
            up.Disabled = at <= FirstMovable();
            up.Pressed += () => Later(() => { _draft = _draft.Moved(id, -1); _selected = id; });
            arrows.AddChild(up);
            Button down = HudTheme.PlainButton("▼");
            down.TooltipText = "Load later (win over the packs above it)";
            down.Disabled = at >= _draft.Enabled.Count - 1;
            down.Pressed += () => Later(() => { _draft = _draft.Moved(id, 1); _selected = id; });
            arrows.AddChild(down);
        }
        return card;
    }

    private static int IndexOf(LoadOrder order, string id)
    {
        for (int i = 0; i < order.Enabled.Count; i++)
            if (order.Enabled[i] == id)
                return i;
        return -1;
    }

    /// <summary>The first place a mod can move to: just after the required packs at the top.</summary>
    private int FirstMovable()
    {
        int first = 0;
        while (first < _draft.Enabled.Count && SimContent.RequiredPacks.Contains(_draft.Enabled[first]))
            first++;
        return first;
    }

    private static string Title(PackReport pack)
    {
        string name = pack.Name.Length > 0 ? pack.Name : pack.Id;
        return pack.Version.Length > 0 ? $"{name}  {pack.Version}" : name;
    }

    private static string StatusLine(PackReport pack) => pack.Status switch
    {
        PackStatus.Loaded => $"{pack.Id} · {pack.Location} · loads {Ordinal(pack.LoadedPosition ?? 0)}" +
            (pack.Overrides.Count > 0 ? $" · overrides {pack.Overrides.Count}" : "") +
            (pack.OverriddenByLater > 0 ? $" · {pack.OverriddenByLater} overridden below" : "") +
            (pack.Warnings > 0 ? $" · {pack.Warnings} warning{(pack.Warnings == 1 ? "" : "s")}" : ""),
        PackStatus.Rejected => $"{pack.Id} · REJECTED: {pack.Reasons.FirstOrDefault() ?? "see the details"}",
        PackStatus.Blocked => $"{pack.Id} · not loaded: a required pack failed",
        PackStatus.Missing => $"{pack.Id} · MISSING: in the load order, not installed",
        PackStatus.Disabled => $"{pack.Id} · {pack.Location} · off",
        _ => $"{pack.Location}/{pack.Folder} · CAN'T BE USED: {pack.Reasons.FirstOrDefault() ?? ""}",
    };

    private static Color StatusColor(PackReport pack) => pack.Status switch
    {
        PackStatus.Loaded => pack.Warnings > 0 ? HudTheme.Caution : HudTheme.Safe,
        PackStatus.Disabled => HudTheme.Muted,
        PackStatus.Missing => HudTheme.Caution,
        _ => HudTheme.Danger,
    };

    private static string Ordinal(int n)
    {
        string suffix = (n % 100) is 11 or 12 or 13 ? "th" : (n % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" };
        return n.ToString(System.Globalization.CultureInfo.InvariantCulture) + suffix;
    }

    // ---------- the details ----------

    private string Details()
    {
        var b = new StringBuilder();
        if (_selected is { } id && _preview.Packs.FirstOrDefault(p => p.Id == id && p.Status != PackStatus.Unusable) is { } pack)
            PackDetails(b, pack);

        if (_preview.Overrides.Count > 0)
        {
            Section(b, $"Every override ({_preview.Overrides.Count}): the last pack named is the one used");
            foreach (ContentOverride o in _preview.Overrides)
                b.Append(Esc($"{o.Id} ({o.Kind}): {o.Chain}")).Append('\n');
        }
        var unusable = _preview.With(PackStatus.Unusable).ToList();
        if (unusable.Count > 0)
        {
            Section(b, "Folders that can't be used");
            foreach (PackReport p in unusable)
            {
                b.Append(Esc($"{p.Location}/{p.Folder}: {string.Join(" ", p.Reasons)}")).Append('\n');
                AppendDiagnostics(b, p);
            }
        }
        if (_preview.Notes.Count > 0)
        {
            Section(b, "Notes");
            foreach (string note in _preview.Notes)
                b.Append(Esc(note)).Append('\n');
        }
        b.Append('\n').Append(Colored(HudTheme.Muted, $"Mods folder: {GameMods.ModsFolderOnDisk}"));
        if (GameMods.RepoModsFolder() is { } repo)
            b.Append('\n').Append(Colored(HudTheme.Muted, $"Repo mods (editor only): {repo}"));
        return b.ToString();
    }

    private void PackDetails(StringBuilder b, PackReport pack)
    {
        b.Append("[b]").Append(Esc(pack.Name.Length > 0 ? pack.Name : pack.Id)).Append("[/b]  ")
            .Append(Colored(HudTheme.Muted, $"{pack.Id} {pack.Version}")).Append('\n');
        if (pack.Location.Length > 0)
            b.Append(Colored(HudTheme.Muted, $"{pack.Location}/{pack.Folder}" +
                (pack.Required ? $" · always loaded: {SimContent.ModOptions.RequiredReason}" : ""))).Append('\n');
        if (pack.Description.Length > 0)
            b.Append(Esc(pack.Description)).Append('\n');
        b.Append('\n');

        int total = _preview.With(PackStatus.Loaded).Count();
        string state = pack.Status switch
        {
            PackStatus.Loaded => $"Loads {Ordinal(pack.LoadedPosition ?? 0)} of {total}" +
                (pack.RequestedPosition is { } asked && asked != pack.LoadedPosition ? $" (listed {Ordinal(asked)})" : ""),
            PackStatus.Rejected => "Rejected: it won't load",
            PackStatus.Blocked => "Not loaded: a required pack failed, so nothing loads",
            PackStatus.Missing => "Missing: the load order names it, but it isn't installed",
            PackStatus.Disabled => "Off: installed, not loaded",
            _ => "Can't be used",
        };
        b.Append(Colored(StatusColor(pack), state)).Append('\n');
        foreach (string reason in pack.Reasons)
            b.Append(Esc("• " + reason)).Append('\n');
        if (pack.Dependencies.Count > 0)
            b.Append(Esc("Depends on: " + string.Join(", ", pack.Dependencies))).Append('\n');

        if (pack.Status == PackStatus.Loaded)
        {
            b.Append(Esc($"Adds {pack.Added.Count}" + (pack.Added.Count > 0 ? ": " + ListIds(pack.Added) : ""))).Append('\n');
            if (pack.Overrides.Count > 0)
            {
                Section(b, $"Overrides {pack.Overrides.Count}");
                foreach (ContentOverride o in pack.Overrides)
                {
                    string before = o.Before(pack.Id) ?? o.Original;
                    string fate = o.Winner == pack.Id
                        ? "this pack's version is used"
                        : $"{o.Winner} overrides it again, so {o.Winner}'s is used";
                    b.Append(Esc($"{o.Id} ({o.Kind}): replaces {before}'s; ")).Append(Colored(o.Winner == pack.Id ? HudTheme.Safe : HudTheme.Caution, fate)).Append('\n');
                }
            }
            var lost = _preview.Overrides.Where(o => o.IsOverriddenAfter(pack.Id)).ToList();
            if (lost.Count > 0)
            {
                Section(b, $"Overridden by packs below ({lost.Count})");
                foreach (ContentOverride o in lost)
                    b.Append(Esc($"{o.Id} ({o.Kind}): {o.Winner}'s is used")).Append('\n');
            }
        }
        AppendDiagnostics(b, pack);
    }

    private static void AppendDiagnostics(StringBuilder b, PackReport pack)
    {
        var problems = pack.Diagnostics.Where(d => d.Severity != ContentSeverity.Note).ToList();
        if (problems.Count == 0)
            return;
        Section(b, $"Problems in its files ({problems.Count})");
        foreach (ContentDiagnostic d in problems)
        {
            Color color = d.Severity == ContentSeverity.Error ? HudTheme.Danger : HudTheme.Caution;
            b.Append(Colored(color, $"{d.Code} {d.SeverityLabel} {d.Location}")).Append('\n');
            b.Append(Esc("  " + d.Message)).Append('\n');
        }
    }

    private static string ListIds(IReadOnlyList<ContentId> ids)
    {
        string shown = string.Join(", ", ids.Take(MaxListedIds).Select(i => i.Value));
        return ids.Count > MaxListedIds ? $"{shown} and {ids.Count - MaxListedIds} more" : shown;
    }

    private static void Section(StringBuilder b, string heading) =>
        b.Append('\n').Append(Colored(HudTheme.Amber, heading.ToUpperInvariant())).Append('\n');

    private static string Esc(string text) => HudTheme.Escape(text);

    private static string Colored(Color color, string text) => $"[color={HudTheme.Hex(color)}]{Esc(text)}[/color]";

    // ---------- helpers ----------

    private static Button AddButton(Container parent, string text, string hint, Action onPressed)
    {
        Button button = HudTheme.PlainButton(text);
        button.CustomMinimumSize = new Vector2(0, 34);
        button.TooltipText = hint;
        button.AddThemeFontSizeOverride("font_size", HudTheme.TextSize);
        button.Pressed += onPressed;
        parent.AddChild(button);
        return button;
    }

    private static Label Wrapped(string text, int size, Color color, float width)
    {
        Label label = HudTheme.Text(text, size, color);
        label.CustomMinimumSize = new Vector2(width, 0);
        return label;
    }
}
