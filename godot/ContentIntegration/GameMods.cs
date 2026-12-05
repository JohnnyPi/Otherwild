#nullable enable
using System.Collections.Generic;
using System.Linq;
using Otherwild.Content;
using Otherwild.Sim.ContentIntegration;
using Godot;

namespace Otherwild.Game.ContentIntegration;

/// <summary>
/// Where the game finds packs, and the player's load order (M0). Packs come from three places, in this order:
/// <list type="bullet">
/// <item><b>built-in</b>: <c>res://Content/packs</c>, the game's own packs (the default pack, required);</item>
/// <item><b>mods</b>: <c>user://mods</c>, one folder per mod with its <c>pack.yaml</c> (on Windows,
/// <c>%APPDATA%\Godot\app_userdata\Otherwild\mods</c>);</item>
/// <item><b>repo-mods</b>: run from the editor only, the repo's <c>content/mods</c> (the example mods).</item>
/// </list>
/// A pack ID found twice keeps its first copy, so a mod copied into <c>user://mods</c> wins over the repo's.
/// The load order is <c>user://mods/load_order.yaml</c>; with none, only the required packs load. Each load writes its
/// report to <c>user://mods/load_report.txt</c>.
/// </summary>
public static class GameMods
{
    public const string ModsRoot = "user://mods";
    public const string ReportFile = "load_report.txt";

    public static string LoadOrderPath => ModsRoot + "/" + LoadOrder.FileName;
    public static string ReportPath => ModsRoot + "/" + ReportFile;

    /// <summary>The mods folder as an OS path, for messages and for opening it.</summary>
    public static string ModsFolderOnDisk => ProjectSettings.GlobalizePath(ModsRoot);

    /// <summary>The places packs are found, the game's own first.</summary>
    public static IReadOnlyList<PackFolder> Folders()
    {
        EnsureModsFolder();
        var folders = new List<PackFolder>
        {
            new("built-in", new GodotContentSource(), BuiltIn: true),
            new("mods", new GodotContentSource(ModsRoot)),
        };
        if (RepoModsFolder() is { } repo)
            folders.Add(new PackFolder("repo-mods", new FileSystemContentSource(repo)));
        return folders;
    }

    /// <summary>Run from the editor, the repo's content/mods (if it's there); null in an exported game.</summary>
    public static string? RepoModsFolder()
    {
        if (!OS.HasFeature("editor"))
            return null;
        string folder = System.IO.Path.GetFullPath(System.IO.Path.Combine(ProjectSettings.GlobalizePath("res://"), "..", "content", "mods"));
        return System.IO.Directory.Exists(folder) ? folder : null;
    }

    /// <summary>Every pack in every location, found afresh.</summary>
    public static PackCatalog Scan() => PackCatalog.Scan(Folders());

    /// <summary>
    /// The saved load order, or the default (the required packs) when there's none or it can't be read; then
    /// <paramref name="problem"/> says why.
    /// </summary>
    public static LoadOrder ReadOrder(out string? problem)
    {
        problem = null;
        if (!Godot.FileAccess.FileExists(LoadOrderPath))
            return SimContent.DefaultOrder;
        byte[] bytes = Godot.FileAccess.GetFileAsBytes(LoadOrderPath);
        LoadOrder? order = LoadOrder.Read(bytes, LoadOrder.FileName, out IReadOnlyList<ContentDiagnostic> diagnostics);
        if (order is not null)
            return order;
        problem = $"{LoadOrderPath} can't be read, so only the default pack loads: " +
            string.Join(" ", diagnostics.Where(d => d.Severity == ContentSeverity.Error).Select(d => $"{d.Location}: {d.Message}"));
        return SimContent.DefaultOrder;
    }

    /// <summary>Saves the load order. False, with the reason, if the file can't be written.</summary>
    public static bool WriteOrder(LoadOrder order, out string? problem)
    {
        EnsureModsFolder();
        using Godot.FileAccess? file = Godot.FileAccess.Open(LoadOrderPath, Godot.FileAccess.ModeFlags.Write);
        if (file is null)
        {
            problem = $"Couldn't write {LoadOrderPath}: {Godot.FileAccess.GetOpenError()}.";
            return false;
        }
        file.StoreString(order.ToYaml());
        problem = null;
        return true;
    }

    /// <summary>Writes the load report beside the load order, for reading outside the game.</summary>
    public static void WriteReport(ModLoadReport report)
    {
        EnsureModsFolder();
        using Godot.FileAccess? file = Godot.FileAccess.Open(ReportPath, Godot.FileAccess.ModeFlags.Write);
        if (file is null)
        {
            GD.PushWarning($"Mods: couldn't write {ReportPath}: {Godot.FileAccess.GetOpenError()}.");
            return;
        }
        file.StoreString(ModReportText.Write(report));
    }

    /// <summary>Opens the mods folder in the system's file manager.</summary>
    public static void OpenModsFolder()
    {
        EnsureModsFolder();
        Error result = OS.ShellOpen(ModsFolderOnDisk);
        if (result != Error.Ok)
            GD.PushWarning($"Mods: couldn't open {ModsFolderOnDisk} ({result}).");
    }

    private static void EnsureModsFolder()
    {
        if (!DirAccess.DirExistsAbsolute(ModsRoot))
            DirAccess.MakeDirRecursiveAbsolute(ModsRoot);
    }
}
