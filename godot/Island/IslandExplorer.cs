#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Otherwild.Game.Saves;
using Otherwild.Game.Ui;
using Otherwild.Sim.World.Generation;
using Godot;

namespace Otherwild.Game.Island;

/// <summary>
/// Island generator and map. Type a seed (or roll one) and generate; drag to pan, wheel to zoom.
/// Random skips seeds that fail the seed checks (<see cref="IslandChecks"/>); a typed seed is always shown,
/// with its failures in the debug view.
/// Basic view shows only what a survivor knows on arrival: the island's outline, and later whatever
/// they have unlocked. Debug view (F9) reveals the whole island: layers (with a legend), roads, facilities, the
/// authored ruins, ley lines, Central Administration's footprint and the rest, and zoomed far enough in it streams
/// the 1 m tiles: buildings, rooms, fences, river beds.
/// Esc goes back to the menu.
/// When the slot picker sent us to choose a new campaign's island, a banner says so, and the walk starts that
/// campaign (an island seed another slot already keeps is refused).
/// </summary>
public partial class IslandExplorer : Node2D
{
    private const float PanelWidth = 330f;
    private const float PanSpeed = 900f;
    private const string PlayScene = "res://Main.tscn";
    /// <summary>Screen pixels per grid cell at which the debug view starts streaming 1 m tiles (1.5 px per tile).</summary>
    private const float TileZoom = 192f;
    private const float MaxZoom = 128f * 16f;

    private IslandWorld? _world;
    private Task<SeedSearch>? _job;
    private volatile string _stage = "";
    private ulong _jobStarted;

    private Sprite2D _sprite = null!;
    private IslandOverlay _overlay = null!;
    private SpawnMarker _marker = null!;
    /// <summary>Where the left button went down, to tell a click (pick a spot) from a drag (pan).</summary>
    private Vector2? _pressedAt;
    private IslandTileLayer _tiles = null!;
    private Camera2D _camera = null!;
    private float _zoom = 1f;

    private SpinBox _seed = null!;
    private OptionButton _size = null!;
    private Button _generate = null!;
    private CheckButton _debug = null!;
    private Label _status = null!;
    private Control _debugBox = null!;
    private Control _basicBox = null!;
    private OptionButton _layer = null!;
    private Button _legendToggle = null!;
    private VBoxContainer _legend = null!;
    private RichTextLabel _facts = null!;
    private RichTextLabel _hover = null!;

    // Crosswake Island is generated at 100% (D-12); the smaller sizes stay for quick looks
    private static readonly (string Name, double Scale)[] Sizes = { ("Small (50%)", 50), ("Medium (75%)", 75), ("Crosswake Island (100%)", 100) };
    // null is the sectors-and-powers layer, drawn here rather than by the sim (P4f)
    private static readonly (string Name, MapLayer? Layer)[] Layers =
    {
        ("Biomes", MapLayer.Biomes), ("Height", MapLayer.Height), ("Rainfall", MapLayer.Rain), ("Regions", MapLayer.Regions),
        ("Facility areas", MapLayer.Areas), ("Sectors and powers", null),
    };

    private bool DebugOn => _debug.ButtonPressed;

    public override void _Ready()
    {
        RenderingServer.SetDefaultClearColor(new Color(0.02f, 0.02f, 0.03f));
        var font = GameFont.Load();

        _sprite = new Sprite2D { Centered = false, TextureFilter = TextureFilterEnum.Nearest };
        AddChild(_sprite);
        _tiles = new IslandTileLayer();
        AddChild(_tiles);
        _overlay = new IslandOverlay();
        _overlay.Bind(font);
        AddChild(_overlay);
        _marker = new SpawnMarker();
        AddChild(_marker); // above the overlay, in both views
        _camera = new Camera2D();
        AddChild(_camera);
        _camera.MakeCurrent();

        var layer = new CanvasLayer();
        AddChild(layer);
        BuildPanel(layer, font);
        ApplyMode();
        if (IslandLaunch.World is { } kept)
        {
            // back from a walk: show the island we had
            _world = kept;
            _seed.Value = kept.Params.Seed;
            int size = Array.FindIndex(Sizes, s => s.Scale == kept.Params.Scale);
            if (size >= 0) _size.Selected = size;
            _status.Text = $"Seed {kept.Params.Seed}";
            ShowPicture();
            ShowFacts();
            _overlay.SetWorld(_world);
            _tiles.SetWorld(_world);
            Callable.From(FitView).CallDeferred();
        }
        else StartGeneration();
    }

    /// <summary>Picks a spot to start from (or clears the pick, off the island), marking it on the map.</summary>
    private void Pick(Vector2 at)
    {
        if (_world == null) return;
        double xm = at.X * _world.Shape.Cell, ym = at.Y * _world.Shape.Cell;
        if (xm < 0 || ym < 0 || xm >= _world.WidthM || ym >= _world.HeightM)
        {
            _marker.SetSpot(null);
            return;
        }
        _marker.SetSpot(at);
        _status.Text = $"Start picked: {xm / 1000:0.0} km east, {ym / 1000:0.0} km south. Enter to walk there.";
    }

    /// <summary>Starts the game on foot at the picked spot (or the cursor, if none is picked), on the nearest ground you can stand on.</summary>
    private void WalkHere()
    {
        if (_world == null || _job != null) return;
        Vector2 at = _marker.Spot ?? MouseCell();
        double xm = at.X * _world.Shape.Cell, ym = at.Y * _world.Shape.Cell;
        if (xm < 0 || ym < 0 || xm >= _world.WidthM || ym >= _world.HeightM)
        {
            _status.Text = "Point at the island first.";
            return;
        }
        if (IslandLaunch.NewCampaign is { } campaign && GameSaves.Store.WhyNot(campaign.Slot, _world.Params) is { } why)
        {
            _status.Text = why;
            return;
        }
        _status.Text = "Building the ground…";
        IslandLaunch.WalkAt(_world, xm, ym);
        GetTree().ChangeSceneToFile(PlayScene);
    }

    // ---------- the panel ----------
    private void BuildPanel(CanvasLayer layer, Font font)
    {
        var panel = new PanelContainer
        {
            AnchorBottom = 1f,
            OffsetRight = PanelWidth,
            MouseFilter = Control.MouseFilterEnum.Stop,
            Theme = HudTheme.Build(font),
        };
        panel.AddThemeStyleboxOverride("panel", HudTheme.Box(HudTheme.Panel, HudTheme.Line, 0, 14));
        layer.AddChild(panel);
        // the debug view with its legend open is taller than most screens, so the panel scrolls (wheel over it)
        var scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, FollowFocus = false, FocusMode = Control.FocusModeEnum.None };
        panel.AddChild(scroll);
        var column = HudTheme.Column(8);
        column.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        scroll.AddChild(column);

        var title = HudTheme.Heading("Island generator");
        title.AddThemeColorOverride("font_color", HudTheme.Amber);
        column.AddChild(title);
        if (IslandLaunch.NewCampaign is { } campaign)
        {
            var banner = HudTheme.Text($"New campaign for slot {campaign.Slot} ({campaign.Difficulty}): generate an island, click where to start, then press Enter.",
                HudTheme.SmallSize, HudTheme.Caution);
            banner.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            column.AddChild(banner);
        }

        column.AddChild(HudTheme.Heading("Seed"));
        var seedRow = new HBoxContainer();
        column.AddChild(seedRow);
        _seed = new SpinBox { MinValue = 0, MaxValue = uint.MaxValue, Step = 1, Value = 7, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        seedRow.AddChild(_seed);
        Button roll = HudTheme.PlainButton("Random");
        roll.Pressed += RollIsland;
        seedRow.AddChild(roll);

        column.AddChild(HudTheme.Heading("Size"));
        _size = new OptionButton { FocusMode = Control.FocusModeEnum.None };
        foreach ((string name, double _) in Sizes) _size.AddItem(name);
        _size.Selected = 2;
        column.AddChild(_size);

        _generate = HudTheme.PlainButton("Generate  (G)");
        _generate.Pressed += StartGeneration;
        column.AddChild(_generate);
        _status = HudTheme.Text("", HudTheme.SmallSize, HudTheme.Muted);
        column.AddChild(_status);

        _debug = new CheckButton { Text = "Debug view: reveal everything  (F9)", FocusMode = Control.FocusModeEnum.None };
        _debug.AddThemeFontSizeOverride("font_size", HudTheme.SmallSize);
        _debug.Toggled += _ => ApplyMode();
        column.AddChild(_debug);

        // basic view: the outline and what has been unlocked
        var basic = HudTheme.Column(6);
        _basicBox = basic;
        column.AddChild(basic);
        basic.AddChild(HudTheme.Heading("Known so far"));
        basic.AddChild(HudTheme.Text("The island's outline, as seen from the boat.", HudTheme.SmallSize));
        basic.AddChild(HudTheme.Heading("Unlocks"));
        basic.AddChild(HudTheme.Text("Nothing yet. Maps, survey data and facility records will fill this in.", HudTheme.SmallSize, HudTheme.Muted));

        // debug view: layers, overlays and the numbers
        var debug = HudTheme.Column(6);
        _debugBox = debug;
        column.AddChild(debug);
        debug.AddChild(HudTheme.Heading("Layer"));
        _layer = new OptionButton { FocusMode = Control.FocusModeEnum.None };
        foreach ((string name, MapLayer? _) in Layers) _layer.AddItem(name);
        _layer.ItemSelected += _ =>
        {
            ShowPicture();
            ShowLegend();
        };
        debug.AddChild(_layer);
        debug.AddChild(HudTheme.Heading("Show"));
        var grid = new GridContainer { Columns = 2 };
        debug.AddChild(grid);
        AddToggle(grid, "Rivers", () => _overlay.Rivers, v => _overlay.Rivers = v);
        AddToggle(grid, "Roads", () => _overlay.Roads, v => _overlay.Roads = v);
        AddToggle(grid, "Facilities", () => _overlay.Sites, v => _overlay.Sites = v);
        AddToggle(grid, "Paddocks", () => _overlay.Paddocks, v => _overlay.Paddocks = v);
        AddToggle(grid, "Transit", () => _overlay.Transit, v => _overlay.Transit = v);
        AddToggle(grid, "Power lines", () => _overlay.Power, v => _overlay.Power = v);
        AddToggle(grid, "Caves, wrecks, ruins", () => _overlay.Relics, v => _overlay.Relics = v);
        AddToggle(grid, "Ley lines", () => _overlay.LeyLines, v => _overlay.LeyLines = v);
        AddToggle(grid, "Authored ruins", () => _overlay.AuthoredRuins, v => _overlay.AuthoredRuins = v);
        AddToggle(grid, "Central Admin.", () => _overlay.Adm, v => _overlay.Adm = v);
        _legendToggle = HudTheme.PlainButton("▸ Legend");
        _legendToggle.Alignment = HorizontalAlignment.Left;
        _legendToggle.Pressed += () =>
        {
            _legend.Visible = !_legend.Visible;
            ShowLegend();
        };
        debug.AddChild(_legendToggle);
        _legend = HudTheme.Column(3);
        _legend.Visible = false;
        debug.AddChild(_legend);
        debug.AddChild(HudTheme.Heading("Island"));
        _facts = HudTheme.Rich(HudTheme.SmallSize);
        debug.AddChild(_facts);

        column.AddChild(HudTheme.Heading("Under the cursor"));
        _hover = HudTheme.Rich(HudTheme.SmallSize);
        _hover.CustomMinimumSize = new Vector2(0, 90);
        column.AddChild(_hover);

        column.AddChild(new Control { SizeFlagsVertical = Control.SizeFlags.ExpandFill });
        column.AddChild(HudTheme.Text("Drag to pan, wheel to zoom, Home to fit. In the debug view, zoom far in to see the 1 m tiles; E saves the 320 m around the cursor as a .owmap.", HudTheme.SmallSize, HudTheme.Muted));
        column.AddChild(HudTheme.Text("Click a spot to pick it, then press Enter to walk there.", HudTheme.SmallSize, HudTheme.Amber));
        Button back = HudTheme.PlainButton("Back to menu  (Esc)");
        back.Pressed += () => GetTree().ChangeSceneToFile(FrontMenu.MenuScene);
        column.AddChild(back);
    }

    private void AddToggle(Container parent, string text, Func<bool> get, Action<bool> set)
    {
        var box = new CheckBox { Text = text, ButtonPressed = get(), FocusMode = Control.FocusModeEnum.None };
        box.Toggled += on =>
        {
            set(on);
            _overlay.QueueRedraw();
            ShowLegend();
        };
        parent.AddChild(box);
    }

    // ---------- generating ----------
    /// <summary>Generates the typed seed and shows it, whether or not it passes the seed checks.</summary>
    private void StartGeneration()
    {
        if (_job != null) return; // one at a time
        Begin(new[] { (uint)_seed.Value });
    }

    /// <summary>Rolls random seeds and shows the first that passes the seed checks (up to IslandSeeds.MaxTries).</summary>
    private void RollIsland()
    {
        if (_job != null) return;
        var seeds = new uint[IslandSeeds.MaxTries];
        for (int k = 0; k < seeds.Length; k++) seeds[k] = GD.Randi(); // rolled here: GD stays on the main thread
        _seed.Value = seeds[0];
        Begin(seeds);
    }

    private void Begin(uint[] seeds)
    {
        var p = new IslandParams { Seed = seeds[0], Scale = Sizes[Math.Max(0, _size.Selected)].Scale };
        _stage = "Starting";
        _jobStarted = Time.GetTicksMsec();
        _generate.Disabled = true;
        _job = Task.Run(() => IslandSeeds.FirstPassing(p, seeds, stage => _stage = stage));
    }

    public override void _Process(double delta)
    {
        if (_job != null)
        {
            if (!_job.IsCompleted)
            {
                _status.Text = $"{_stage}… {(Time.GetTicksMsec() - _jobStarted) / 1000.0:0.0} s";
            }
            else
            {
                Task<SeedSearch> job = _job;
                _job = null;
                _generate.Disabled = false;
                if (job.IsFaulted)
                {
                    _status.Text = "Generation failed: " + (job.Exception?.GetBaseException().Message ?? "unknown error");
                    GD.PushError(job.Exception?.ToString() ?? "island generation failed");
                }
                else
                {
                    SeedSearch found = job.Result;
                    _world = found.World;
                    _seed.Value = _world.Params.Seed;
                    IslandLaunch.Remember(_world);
                    _status.Text = StatusAfter(found, (Time.GetTicksMsec() - _jobStarted) / 1000.0);
                    ShowPicture();
                    ShowFacts();
                    _overlay.SetWorld(_world);
                    _tiles.SetWorld(_world);
                    _marker.SetSpot(null); // a new island: nothing picked yet
                    FitView();
                }
            }
        }

        Vector2 dir = Vector2.Zero;
        if (_seed.GetLineEdit().HasFocus()) dir = Vector2.Zero;
        else
        {
            if (Input.IsPhysicalKeyPressed(Key.W) || Input.IsPhysicalKeyPressed(Key.Up)) dir.Y -= 1;
            if (Input.IsPhysicalKeyPressed(Key.S) || Input.IsPhysicalKeyPressed(Key.Down)) dir.Y += 1;
            if (Input.IsPhysicalKeyPressed(Key.A) || Input.IsPhysicalKeyPressed(Key.Left)) dir.X -= 1;
            if (Input.IsPhysicalKeyPressed(Key.D) || Input.IsPhysicalKeyPressed(Key.Right)) dir.X += 1;
        }
        if (dir != Vector2.Zero) _camera.Position += dir * PanSpeed * (float)delta / _zoom;

        bool tileView = DebugOn && _zoom >= TileZoom && _world != null;
        _tiles.Visible = tileView;
        _overlay.SetTileView(tileView);
        if (tileView)
        {
            Vector2 view = GetViewportRect().Size;
            _tiles.Stream(new Rect2(_camera.Position - view / 2f / _zoom, view / _zoom));
        }
        UpdateHover();
    }

    /// <summary>The status line after generating: each skipped seed and why, then what is shown.</summary>
    private static string StatusAfter(SeedSearch found, double seconds)
    {
        var lines = found.Skipped.Select(s => s.Describe()).ToList();
        uint seed = found.World.Params.Seed;
        IslandValidation v = found.World.Validate();
        if (found.Found)
            lines.Add($"Seed {seed} generated in {seconds:0.0} s" + (v.Warnings.Count > 0 ? $" ({v.Warnings.Count} warning{(v.Warnings.Count == 1 ? "" : "s")}, F9)" : ""));
        else if (found.Skipped.Count > 0)
            lines.Add($"No seed passed in {found.Skipped.Count + 1} tries; showing seed {seed}, which fails: {v.FailureSummary}");
        else
            lines.Add($"Seed {seed} generated in {seconds:0.0} s; it fails the seed checks: {v.FailureSummary}");
        return string.Join("\n", lines);
    }

    // ---------- what is shown ----------
    private void ApplyMode()
    {
        bool debug = DebugOn;
        _debugBox.Visible = debug;
        _basicBox.Visible = !debug;
        _overlay.Visible = debug;
        ShowPicture();
        ShowLegend();
    }

    private void ShowPicture()
    {
        if (_world == null) return;
        MapLayer? layer = DebugOn ? Layers[Math.Max(0, _layer.Selected)].Layer : MapLayer.Outline;
        byte[] pixels = layer is { } shown ? IslandMapImage.Render(_world, shown) : SectorMapImage.Render(_world);
        Image image = Image.CreateFromData(_world.Shape.Nx, _world.Shape.Ny, false, Image.Format.Rgba8, pixels);
        _sprite.Texture = ImageTexture.CreateFromImage(image);
    }

    private void ShowFacts()
    {
        if (_world == null) return;
        IslandShape s = _world.Shape;
        IslandWorks k = _world.Works;
        int land = 0;
        double peak = 0;
        for (int i = 0; i < s.N; i++)
        {
            if (s.Land[i] == 0) continue;
            land++;
            peak = Math.Max(peak, s.Height[i]);
        }
        double km2 = land * s.Cell * s.Cell / 1e6;
        var lines = new List<string>
        {
            $"{_world.WidthM / 1000:0} × {_world.HeightM / 1000:0} km frame, {km2:0} km² of land",
            $"Peak {peak:0} m, {s.Rivers.Count} rivers, {s.Lakes.Count} lakes, {s.Falls.Count} falls",
            $"{k.Sites.Count} facilities, {k.Paddocks.Count} paddocks, {k.Program.Outstations.Count} outstations",
            $"{k.AuthoredRuins.Count(q => q.Placed)} of {IslandWorks.AuthoredRuinTypes.Length} authored ruins, {k.LeyRoutes.Count} ley lines",
            "States: " + string.Join(", ", k.Program.States.Select(st => $"{st.Sector} {st.State}")),
            $"{k.RoadKm:0} km of road, {k.Bridges} bridges, {k.Tunnels} tunnels",
            $"{k.Lifts.Count} lifts, tram {(k.Tram != null ? $"{k.Tram.Km:0.0} km" : "none")}, monorail {(k.Monorail != null ? $"{k.Monorail.Km:0.0} km" : "none")}",
            $"{k.Caves.Count} caves, {k.Wrecks.Count} wrecks, {k.Ruins.Count} ruins",
        };
        IslandValidation v = _world.Validate();
        if (v.Passed)
            lines.Add($"[color={HudTheme.Hex(HudTheme.Safe)}]Seed checks: passed{(v.Warnings.Count == 0 ? ", no warnings" : "")}[/color]");
        foreach (CheckResult f in v.Failures)
            lines.Add($"[color={HudTheme.Hex(HudTheme.Danger)}]Fails {HudTheme.Escape(f.Name)}:[/color] {HudTheme.Escape(f.Reason)}");
        foreach (CheckResult w in v.Warnings)
            lines.Add($"[color={HudTheme.Hex(HudTheme.Caution)}]Warning:[/color] {HudTheme.Escape(w.Reason)}");
        _facts.Text = string.Join("\n", lines);
    }

    private Vector2 MouseCell()
    {
        Vector2 view = GetViewportRect().Size, mouse = GetViewport().GetMousePosition();
        return _camera.Position + (mouse - view / 2f) / _zoom;
    }

    private void UpdateHover()
    {
        if (_world == null) { _hover.Text = ""; return; }
        IslandShape s = _world.Shape;
        Vector2 at = MouseCell();
        int x = Mathf.FloorToInt(at.X), y = Mathf.FloorToInt(at.Y);
        if (GetViewport().GetMousePosition().X < PanelWidth || x < 0 || y < 0 || x >= s.Nx || y >= s.Ny) { _hover.Text = ""; return; }
        int i = y * s.Nx + x;
        double xm = at.X * s.Cell, ym = at.Y * s.Cell;
        bool land = s.Land[i] != 0;
        if (!DebugOn)
        {
            _hover.Text = land ? "Land. Unexplored." : "Open sea.";
            return;
        }
        IslandClimate c = _world.Climate;
        var lines = new List<string> { $"{xm / 1000:0.0} km east, {ym / 1000:0.0} km south" };
        if (!land)
        {
            lines.Add(s.Sea[i] switch { SeaBand.Reef => "Reef", SeaBand.Lagoon => "Lagoon", SeaBand.Shelf => "Shallow sea", _ => "Deep sea" });
        }
        else
        {
            lines.Add($"{Legend.Biomes[c.Biomes[i]].Name}, {s.Height[i]:0} m");
            lines.Add($"{Legend.Regions[c.Regions[i]].Name}");
            lines.Add($"{s.Rain[i]:0} mm rain, {c.Temperature[i]:0.0} °C, slope {c.SlopeDeg[i]:0}°");
            if (_world.Works.PaddockCell[i] >= 0) lines.Add(_world.Works.Paddocks[_world.Works.PaddockCell[i]].Name);
            FacilityAreas areas = _world.Areas();
            int area = areas.AreaOf(i);
            if (area >= 0)
                lines.Add($"Area of {HudTheme.Escape(_world.Works.Sites[area].Name)}, park-map sheet {areas.SheetOf(i) + 1} of {FacilityAreas.SheetCount}"
                    + (areas.SheetOf(i) == areas.FacilitySheet(area) ? " (the facility's own)" : ""));
        }
        if (_tiles.Visible)
        {
            if (_tiles.TryGetTile(xm, ym, out IslandChunk chunk, out int tile))
            {
                string cover = CoverLegend.Looks[chunk.Cover[tile]].Name;
                float water = chunk.Water[tile];
                lines.Add(float.IsNaN(water)
                    ? $"[color={HudTheme.Hex(HudTheme.Safe)}]Tile:[/color] {cover}, {chunk.Height[tile]:0.0} m"
                    : $"[color={HudTheme.Hex(HudTheme.Safe)}]Tile:[/color] {cover}, {water - chunk.Height[tile]:0.0} m deep");
                if (chunk.Label[tile] >= 0) lines.Add(HudTheme.Escape(_world.Works.Labels[chunk.Label[tile]]));
            }
            else lines.Add($"Building tiles… ({_tiles.PendingCount} chunks on the way)");
        }
        Site? near = null;
        double best = double.MaxValue;
        foreach (Site t in _world.Works.Sites)
        {
            double d = Math.Sqrt((t.X - xm) * (t.X - xm) + (t.Y - ym) * (t.Y - ym));
            if (d < Math.Max(t.R, 6 * s.Cell / Math.Max(_zoom, 0.01)) && d < best) { best = d; near = t; }
        }
        if (near != null)
        {
            lines.Add($"[color={HudTheme.Hex(HudTheme.Amber)}]{HudTheme.Escape(near.Name)}[/color]");
            lines.Add(OwnerLine(_world.Works, near));
            if (near.Nearest is { } n) lines.Add($"Nearest: {HudTheme.Escape(n.Name)}, {n.Minutes:0} min on foot");
        }
        else if (NearestAuthoredRuin(_world.Works, xm, ym, 6 * s.Cell / Math.Max(_zoom, 0.01)) is { } ruin)
        {
            lines.Add($"[color={HudTheme.Hex(IslandOverlay.AuthoredColor)}]{ruin.Id} {HudTheme.Escape(ruin.Name)}[/color]");
            string home = ruin.SectorSite >= 0 && ruin.SectorSite < _world.Works.Sites.Count ? _world.Works.Sites[ruin.SectorSite].Name : "its sector";
            lines.Add($"{HudTheme.Escape(home)} is {ruin.FromSector / 1000:0.0} km away");
            if (ruin.Approach is { } way) lines.Add("Reached by " + (ruin.LowTide ? way : $"{way}, {ruin.CausewayM:0} m"));
        }
        _hover.Text = string.Join("\n", lines);
    }

    /// <summary>
    /// Who owns a facility and what they're after; for a sector's site its seeded state (data with no effect yet, P4.11);
    /// for the Court its ruin, and for a survey post its ley line.
    /// </summary>
    private static string OwnerLine(IslandWorks k, Site t)
    {
        string line = $"{HudTheme.Escape(t.Owner)}: {HudTheme.Escape(t.OwnerGoal)}";
        if (t.Sector is { } code && k.Program.States.Find(st => st.Sector == code) is { } state)
            line += $"\nSector {code}, seeded state: {state.State}";
        if (t.Ruin is { } ruin)
            line += $"\nStands on {ruin}";
        if (t.Line is { } key && k.LeyRoutes.Find(r => r.Key == key) is { } route)
            line += $"\nOn the {HudTheme.Escape(route.Name)}";
        return line;
    }

    /// <summary>The placed authored ruin (not the Court's RUIN-07) within its radius or <paramref name="reach"/> metres of a point, nearest first.</summary>
    private static AuthoredRuin? NearestAuthoredRuin(IslandWorks k, double xm, double ym, double reach)
    {
        AuthoredRuin? best = null;
        double bestD = double.MaxValue;
        foreach (AuthoredRuin q in k.AuthoredRuins)
        {
            if (!q.Placed || q.Id == "RUIN-07") continue;
            double d = Math.Sqrt((q.X - xm) * (q.X - xm) + (q.Y - ym) * (q.Y - ym));
            if (d < Math.Max(q.R, reach) && d < bestD)
            {
                bestD = d;
                best = q;
            }
        }
        return best;
    }

    // ---------- the legend ----------
    private const float SwatchWidth = 18f;

    /// <summary>Fills the legend for the layer shown and the marks switched on (only while it's open in the debug view).</summary>
    private void ShowLegend()
    {
        _legendToggle.Text = _legend.Visible ? "▾ Legend" : "▸ Legend";
        foreach (Node child in _legend.GetChildren())
        {
            _legend.RemoveChild(child);
            child.QueueFree();
        }
        if (!_legend.Visible || !DebugOn)
            return;
        (string Name, MapLayer? Layer) shown = Layers[Math.Max(0, _layer.Selected)];
        _legend.AddChild(HudTheme.Text(shown.Name, HudTheme.SmallSize, HudTheme.Amber));
        bool water = true;
        switch (shown.Layer)
        {
            case MapLayer.Biomes:
                foreach (LegendEntry b in Legend.Biomes)
                    if (b.Name is not ("Ocean" or "Lake")) Swatch(Color.FromHtml(b.Color), b.Name);
                break;
            case MapLayer.Regions:
                foreach (LegendEntry r in Legend.Regions)
                    if (r.Name != "Sea") Swatch(Color.FromHtml(r.Color), r.Name);
                break;
            case MapLayer.Height:
                ScaleRows(IslandMapImage.HeightScale, "m");
                break;
            case MapLayer.Rain:
                ScaleRows(IslandMapImage.RainScale, "mm a year");
                break;
            case MapLayer.Areas:
                water = false;
                Note("Each facility's area in its own colour, with dark lines between areas and lighter ones between its park-map sheets.");
                break;
            case null:
                water = false;
                foreach (SectorMapImage.PowerKey key in SectorMapImage.Keys)
                    Swatch(key.Color, $"{IslandWorks.Powers[key.Code].Name} ({key.Code}): {key.Place}");
                Note("Each facility area in its owner's colour; dark lines where two areas meet.");
                break;
        }
        if (water)
            foreach ((string name, (byte R, byte G, byte B) c) in IslandMapImage.WaterKey) Swatch(Color.Color8(c.R, c.G, c.B), name);
        Note("Land is shaded with light from the north-west.");

        _legend.AddChild(HudTheme.Text("On the map", HudTheme.SmallSize, HudTheme.Amber));
        if (_overlay.Rivers) Mark(IslandOverlay.RiverColor, "River (wider with more water)");
        if (_overlay.Roads)
        {
            Mark(IslandOverlay.MainRoad, "Main road", 3f);
            Mark(IslandOverlay.Track, "Track");
        }
        if (_overlay.Paddocks)
        {
            Mark(IslandOverlay.Fence, "Heavy paddock fence", 3f);
            Mark(IslandOverlay.Fence, "Paddock fence");
        }
        if (_overlay.Power) Mark(IslandOverlay.PowerColor, "Power line");
        if (_overlay.Transit)
        {
            Mark(IslandOverlay.LiftColor, "Lift");
            Mark(IslandOverlay.TramColor, "Tram line, ● stops", 3f);
            Mark(IslandOverlay.MonoColor, "Monorail, ■ stations");
        }
        if (_overlay.Relics)
        {
            Swatch(IslandOverlay.CaveColor, "● Cave mouth (lines: its passages)");
            Swatch(IslandOverlay.WreckColor, "✕ Wreck");
            Swatch(IslandOverlay.RuinColor, "□ Ruin");
        }
        if (_overlay.AuthoredRuins)
            Swatch(IslandOverlay.AuthoredColor, "◇ Authored ruin (RUIN-07 is the Court); RUIN-06's way across the reef: dashed at low tide, solid by causeway");
        if (_overlay.LeyLines) Mark(IslandOverlay.LeyLabel, "Ley line (hidden in play until researched)");
        if (_overlay.Adm) Swatch(IslandOverlay.AdmColor, "▭ Central Administration's footprint, ▲ its ways in");
        if (_overlay.Sites)
        {
            Swatch(HudTheme.Amber, "○ Major facility");
            Swatch(HudTheme.Ink, "○ Other facility");
            Swatch(HudTheme.Danger, "● Objective");
        }
    }

    /// <summary>A legend row: a colour block and its meaning.</summary>
    private void Swatch(Color color, string text) => Row(color, text, 12f);

    /// <summary>A legend row for a line on the map: a stroke of the line's colour.</summary>
    private void Mark(Color color, string text, float thickness = 2f) => Row(new Color(color.R, color.G, color.B), text, thickness);

    private void Row(Color color, string text, float height)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 8);
        var block = new ColorRect
        {
            Color = color,
            CustomMinimumSize = new Vector2(SwatchWidth, height),
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        row.AddChild(block);
        // a fixed width: autowrapping labels in a row collapse to nothing (P3d fix2)
        Label label = HudTheme.Text(text, HudTheme.SmallSize);
        label.CustomMinimumSize = new Vector2(PanelWidth - 70f, 0f);
        label.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        row.AddChild(label);
        _legend.AddChild(row);
    }

    private void Note(string text)
    {
        Label label = HudTheme.Text(text, HudTheme.SmallSize, HudTheme.Muted);
        label.CustomMinimumSize = new Vector2(PanelWidth - 44f, 0f);
        _legend.AddChild(label);
    }

    /// <summary>A colour scale as rows: each stop's colour and the value it starts at.</summary>
    private void ScaleRows(IReadOnlyList<(double At, (byte R, byte G, byte B) Color)> stops, string unit)
    {
        for (int k = 0; k < stops.Count; k++)
        {
            (double at, (byte r, byte g, byte b)) = stops[k];
            string text = k == 0 ? $"{at:0} {unit} and below" : k == stops.Count - 1 ? $"{at:0} {unit} and above" : $"{at:0} {unit}";
            Swatch(Color.Color8(r, g, b), text);
        }
        Note("Colours blend between the stops.");
    }

    /// <summary>Debug view: writes the 320 m of island around the cursor as a game map (.owmap) in the user folder.</summary>
    private void ExportHere()
    {
        if (_world == null) return;
        Vector2 at = MouseCell();
        double xm = at.X * _world.Shape.Cell, ym = at.Y * _world.Shape.Cell;
        if (xm < 0 || ym < 0 || xm >= _world.WidthM || ym >= _world.HeightM) return;
        string path = $"user://island_{_world.Params.Seed}_{(int)xm}_{(int)ym}.owmap";
        try
        {
            string text = IslandWindow.ExportOwmap(_world, new IslandChunker(_world), xm, ym);
            using FileAccess? file = FileAccess.Open(path, FileAccess.ModeFlags.Write);
            if (file == null) { _status.Text = "Could not write " + path; return; }
            file.StoreString(text);
            _status.Text = "Saved " + ProjectSettings.GlobalizePath(path);
        }
        catch (Exception e)
        {
            _status.Text = "Export failed: " + e.Message;
            GD.PushError(e.ToString());
        }
    }

    // ---------- the view ----------
    private void SetZoom(float zoom)
    {
        _zoom = Mathf.Clamp(zoom, 0.25f, MaxZoom);
        _camera.Zoom = new Vector2(_zoom, _zoom);
        _overlay.SetZoom(_zoom);
        _marker.SetZoom(_zoom);
    }

    /// <summary>Fits the whole island in the space right of the panel.</summary>
    private void FitView()
    {
        if (_world == null) return;
        Vector2 view = GetViewportRect().Size;
        float w = _world.Shape.Nx, h = _world.Shape.Ny;
        SetZoom(Mathf.Min((view.X - PanelWidth) / w, view.Y / h) * 0.95f);
        // the panel covers the left of the screen, so centre the island in what is left
        _camera.Position = new Vector2(w / 2f - PanelWidth / 2f / _zoom, h / 2f);
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        switch (@event)
        {
            case InputEventMouseButton { Pressed: true } button when button.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown:
            {
                Vector2 view = GetViewportRect().Size, offset = button.Position - view / 2f;
                Vector2 anchor = _camera.Position + offset / _zoom;
                SetZoom(_zoom * (button.ButtonIndex == MouseButton.WheelUp ? 1.2f : 1f / 1.2f));
                _camera.Position = anchor - offset / _zoom; // keep the point under the cursor still
                break;
            }
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } left:
                if (left.Pressed)
                    _pressedAt = left.Position;
                else
                {
                    // a click, not the end of a drag: pick the spot under the cursor
                    if (_pressedAt is { } from && from.DistanceTo(left.Position) < 5f && left.Position.X >= PanelWidth)
                        Pick(MouseCell());
                    _pressedAt = null;
                }
                break;
            case InputEventMouseMotion motion when (motion.ButtonMask & (MouseButtonMask.Left | MouseButtonMask.Middle | MouseButtonMask.Right)) != 0:
                _camera.Position -= motion.Relative / _zoom;
                break;
            case InputEventKey { Pressed: true, Echo: false } key:
                if (key.Keycode == Key.Escape) GetTree().ChangeSceneToFile(FrontMenu.MenuScene);
                else if (key.Keycode == Key.F9) _debug.ButtonPressed = !_debug.ButtonPressed;
                else if (key.Keycode == Key.G) StartGeneration();
                else if (key.Keycode == Key.Home) FitView();
                else if (key.Keycode == Key.E && DebugOn) ExportHere();
                else if (key.Keycode == Key.Enter || key.Keycode == Key.KpEnter) WalkHere();
                break;
        }
    }
}
