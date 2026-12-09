#nullable enable
using System.Linq;
using Otherwild.Content;
using Otherwild.Sim;
using Otherwild.Sim.Actors;
using Otherwild.Sim.ContentIntegration;
using Godot;

namespace Otherwild.Game.ContentIntegration;

/// <summary>
/// The game's content: the packs the player's load order names (M0), loaded once per run, the first time anything asks,
/// and again when the Mods screen applies a new order (<see cref="Reload"/>). The game's own packs are in
/// <c>res://Content/packs</c>; mods are in <c>user://mods</c> (and, run from the editor, the repo's content/mods): see
/// <see cref="GameMods"/>. With no load order saved, only the default pack loads, exactly as before mods existed.
/// <para>
/// The full load report (what loaded in which order, every override, every rejected mod and why) goes to Godot's Output
/// panel and to <c>user://mods/load_report.txt</c>; the Mods screen shows it too. A rejected mod never stops the game; the
/// default pack failing does.
/// </para>
/// <para>
/// Run from the editor, it also checks that the built-in copy has the same fingerprint as the repo's content/packs (the
/// P1b gate): a difference means the copy is stale, and building the project recopies it.
/// </para>
/// <para>
/// The load is in runtime mode (<see cref="SimContent.ModOptions"/>, step 2.1), so every definition must be runtime-ready
/// and a mod with one that isn't is rejected: the sim's items come from it (P2b), and every game is a <see cref="WorldSession"/> made from the registry
/// (<see cref="NewSession"/>, P3a). Nothing can be played without the items (<see cref="RequireItems"/>).
/// </para>
/// </summary>
public static class GameContent
{
    private static ModLoadReport? _report;
    private static ContentLoadResult? _result;
    private static ItemCatalog? _catalog;

    /// <summary>The mod set load's report, loading on first use.</summary>
    public static ModLoadReport Report
    {
        get
        {
            EnsureLoaded();
            return _report!;
        }
    }

    /// <summary>The load's result (the registry and the loaded packs' diagnostics), loading on first use.</summary>
    public static ContentLoadResult Result
    {
        get
        {
            EnsureLoaded();
            return _result!;
        }
    }

    public static ContentRegistry? Registry => Result.Registry;

    /// <summary>
    /// True when the built-in packs have the same fingerprint as the repo's content/packs, false when they differ, null
    /// when it couldn't be checked (an exported game, or no content/packs next to the project).
    /// </summary>
    public static bool? MatchesSource { get; private set; }

    /// <summary>Why the packs loaded but their items can't be used (an item the sim doesn't implement), or null.</summary>
    public static string? ItemsProblem { get; private set; }

    /// <summary>Why the saved load order couldn't be used (only the default pack loaded), or null.</summary>
    public static string? LoadOrderProblem { get; private set; }

    /// <summary>The sim's handlers and the game version (<see cref="SimContent"/>), in runtime mode, as the game plays.</summary>
    public static ContentLoadOptions Options => SimContent.PlayOptions;

    /// <summary>One line for the front menu.</summary>
    public static string Summary
    {
        get
        {
            ModLoadReport report = Report;
            if (Result.Registry is not { } registry)
                return $"Content didn't load: {report.Failure ?? "see the Output panel"}";
            string check = MatchesSource switch
            {
                true => " · same as content/packs",
                false => " · DIFFERS from content/packs: rebuild to recopy",
                null => "",
            };
            string items = Catalog is { } catalog ? $" · {catalog.All.Count} items" : " · items NOT ready: see the Output panel";
            return $"Content: {ModsLine} · {registry.Count} definitions{items} · {registry.Fingerprint[..19]}…{check}";
        }
    }

    /// <summary>The mods part of the summary: <c>default pack only</c>, or <c>2 mods · 1 rejected</c>.</summary>
    public static string ModsLine
    {
        get
        {
            ModLoadReport report = Report;
            int mods = report.ModsLoaded;
            string line = mods == 0 ? "default pack only" : $"{mods} mod{(mods == 1 ? "" : "s")}";
            int rejected = report.With(PackStatus.Rejected).Count();
            if (rejected > 0)
                line += $" · {rejected} rejected";
            int missing = report.With(PackStatus.Missing).Count();
            if (missing > 0)
                line += $" · {missing} missing";
            if (LoadOrderProblem is not null)
                line += " · load order unreadable";
            return line;
        }
    }

    /// <summary>Whether the menu should show the summary as a problem.</summary>
    public static bool Healthy => ItemsReady && MatchesSource != false;

    /// <summary>Whether every mod asked for loaded (no rejected or missing packs, and the load order could be read).</summary>
    public static bool ModsHealthy => Report.Problems == 0 && LoadOrderProblem is null;

    /// <summary>The items, from the loaded content (loading it first if it hasn't been), or null if they didn't come with it.</summary>
    public static ItemCatalog? Catalog => Result.Succeeded ? _catalog : null;

    /// <summary>Whether the items are ready, loading the content first if it hasn't been.</summary>
    public static bool ItemsReady => Catalog is not null;

    /// <summary>Loads the content if it hasn't been, and returns the items; throws, saying why, if they didn't come with it.</summary>
    public static ItemCatalog RequireItems() => Catalog ?? throw new System.InvalidOperationException(
        $"The items come from the content packs, and they didn't load ({Summary}). See the Output panel; building the project recopies the packs.");

    /// <summary>A new game's session on the loaded content: make the simulation in it. Throws if the items aren't ready.</summary>
    public static WorldSession NewSession()
    {
        RequireItems();
        return new WorldSession(Result.Registry!);
    }

    /// <summary>
    /// Loads again from the saved load order, after the Mods screen has written it. Sessions already made keep the content
    /// they were made with; new ones get the new content.
    /// </summary>
    public static void Reload()
    {
        _report = null;
        _result = null;
        _catalog = null;
        EnsureLoaded();
    }

    private static void EnsureLoaded()
    {
        if (_result is null || _report is null)
            Load();
    }

    private static void Load()
    {
        LoadOrder order = GameMods.ReadOrder(out string? problem);
        LoadOrderProblem = problem;
        if (problem is not null)
            GD.PushWarning($"Mods: {problem}");
        ModLoadReport report = SimContent.LoadModSet(GameMods.Folders(), order);
        var result = new ContentLoadResult(report.Registry, report.Diagnostics);
        _catalog = null;
        ItemsProblem = null;
        if (result.Registry is { } loaded)
        {
            try
            {
                _catalog = ItemCatalog.For(loaded);
            }
            catch (System.InvalidOperationException e)
            {
                // the packs loaded, but their items can't be used (an item the sim doesn't implement)
                ItemsProblem = e.Message;
                GD.PushError($"Content: the items aren't ready: {e.Message}");
            }
        }
        foreach (ContentDiagnostic d in result.Diagnostics)
        {
            if (d.Severity == ContentSeverity.Error)
                GD.PushError(d.ToString());
            else if (d.Severity == ContentSeverity.Warning)
                GD.PushWarning(d.ToString());
        }
        foreach (PackReport pack in report.Packs.Where(p => p.Status is PackStatus.Rejected or PackStatus.Missing or PackStatus.Blocked))
            GD.PushWarning($"Mods: {pack.Id} isn't loaded ({pack.Status}): {string.Join(" ", pack.Reasons)}");
        if (report.Failure is { } failure)
            GD.PushError($"Content: nothing loaded: {failure}");
        GD.Print("Content load report:\n" + ModReportText.Write(report));
        GameMods.WriteReport(report);
        _report = report;
        _result = result;
        MatchesSource = CompareWithSource();
        GD.Print(report.Registry is { } registry
            ? $"Content: {report.Summary}; {registry.Count} definitions, {registry.NotRuntimeReady.Count} not runtime-ready, {registry.Fingerprint}"
            : $"Content: FAILED to load ({report.Failure}).");
    }

    /// <summary>The built-in packs on their own, against the repo's content/packs: the same fingerprint, or a stale copy.</summary>
    private static bool? CompareWithSource()
    {
        if (!OS.HasFeature("editor"))
            return null;
        string folder = System.IO.Path.GetFullPath(System.IO.Path.Combine(ProjectSettings.GlobalizePath("res://"), "..", "content", "packs"));
        if (!System.IO.Directory.Exists(folder))
            return null;
        ContentLoadResult fromGodot = ContentLoader.LoadFrom(new GodotContentSource(), Options);
        if (fromGodot.Registry is not { } godotRegistry)
        {
            GD.PushError($"Content: {GodotContentSource.DefaultRoot} doesn't load on its own; build the project to recopy it.");
            return false;
        }
        ContentLoadResult fromDisk = ContentLoader.LoadFrom(new FileSystemContentSource(folder), Options);
        if (fromDisk.Registry is not { } diskRegistry)
        {
            GD.PushError($"Content: {folder} doesn't load on its own; run content validate on it.");
            return false;
        }
        if (diskRegistry.Fingerprint == godotRegistry.Fingerprint)
        {
            GD.Print($"Content: the built-in packs have the same fingerprint as {folder}.");
            return true;
        }
        GD.PushError($"Content: {GodotContentSource.DefaultRoot} has {godotRegistry.Fingerprint}, but {folder} has {diskRegistry.Fingerprint}. " +
            "The copy is stale: build the project to recopy it.");
        return false;
    }
}
