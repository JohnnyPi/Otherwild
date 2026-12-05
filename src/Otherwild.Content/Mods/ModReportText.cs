#nullable enable
using System.Text;

namespace Otherwild.Content;

/// <summary>
/// A <see cref="ModLoadReport"/> as plain text (M0): what the runner prints, what the game writes beside the load order,
/// and what the Mods screen shows. Sections: the result, the load order, overrides, rejected and missing packs,
/// disabled packs, unusable folders, notes.
/// </summary>
public static class ModReportText
{
    public static string Write(ModLoadReport report, bool withDiagnostics = true)
    {
        var w = new StringBuilder();
        w.Append(report.Succeeded ? "Result: loaded. " : "Result: NOTHING LOADED. ").Append(report.Summary).Append('\n');
        if (report.Fingerprint is { } fingerprint)
            w.Append("Fingerprint: ").Append(fingerprint).Append('\n');
        w.Append("Load order asked for: ").Append(report.Requested.Enabled.Count == 0 ? "(none)" : report.Requested.ToString()).Append('\n');

        var loaded = report.With(PackStatus.Loaded).ToList();
        if (loaded.Count > 0)
        {
            w.Append("\nLoaded, in load order (when two packs define the same ID, the later one wins):\n");
            foreach (PackReport pack in loaded)
            {
                w.Append($"  {pack.LoadedPosition}. {pack.Id} {pack.Version}  [{Where(pack)}]  {Counts(pack)}\n");
                foreach (string reason in pack.Reasons)
                    w.Append("       ").Append(reason).Append('\n');
            }
        }

        if (report.Overrides.Count > 0)
        {
            w.Append($"\nOverrides ({report.Overrides.Count} ID{(report.Overrides.Count == 1 ? "" : "s")} defined by more than one pack; the last one is used):\n");
            foreach (ContentOverride o in report.Overrides)
                w.Append($"  {o.Id} ({o.Kind}): {o.Chain}  → uses {o.Winner}'s\n");
        }

        foreach (PackStatus status in new[] { PackStatus.Rejected, PackStatus.Blocked, PackStatus.Missing })
        {
            var packs = report.With(status).ToList();
            if (packs.Count == 0)
                continue;
            w.Append('\n').Append(Heading(status)).Append(":\n");
            foreach (PackReport pack in packs)
                WritePack(w, pack, withDiagnostics);
        }

        var disabled = report.With(PackStatus.Disabled).ToList();
        if (disabled.Count > 0)
        {
            w.Append("\nInstalled but not enabled:\n");
            foreach (PackReport pack in disabled)
                w.Append($"  {pack.Id} {pack.Version}  [{Where(pack)}]\n");
        }

        var unusable = report.With(PackStatus.Unusable).ToList();
        if (unusable.Count > 0)
        {
            w.Append("\nFound but unusable:\n");
            foreach (PackReport pack in unusable)
                WritePack(w, pack, withDiagnostics);
        }

        if (report.Notes.Count > 0)
        {
            w.Append("\nNotes:\n");
            foreach (string note in report.Notes)
                w.Append("  ").Append(note).Append('\n');
        }

        if (withDiagnostics)
        {
            var problems = report.Diagnostics.Where(d => d.Severity != ContentSeverity.Note).ToList();
            if (problems.Count > 0)
            {
                w.Append("\nWarnings in the loaded packs:\n");
                foreach (ContentDiagnostic d in problems)
                    w.Append("  ").Append(d.ToString().Replace("\n", "\n  ")).Append('\n');
            }
        }
        return w.ToString().ReplaceLineEndings("\n");
    }

    /// <summary>A loaded pack's counts: <c>adds 2 · overrides 1 · 1 overridden later</c>.</summary>
    public static string Counts(PackReport pack)
    {
        var parts = new List<string> { $"adds {pack.Added.Count}" };
        if (pack.Overrides.Count > 0)
            parts.Add($"overrides {pack.Overrides.Count}");
        if (pack.OverriddenByLater > 0)
            parts.Add($"{pack.OverriddenByLater} overridden later");
        if (pack.Warnings > 0)
            parts.Add($"{pack.Warnings} warning{(pack.Warnings == 1 ? "" : "s")}");
        return string.Join(" · ", parts);
    }

    /// <summary>Where a pack is: <c>built-in/otherwild_default_pack, required</c>.</summary>
    public static string Where(PackReport pack)
    {
        string place = pack.Location.Length == 0 ? "" : pack.Location + "/" + pack.Folder;
        if (pack.Required)
            place = place.Length == 0 ? "required" : place + ", required";
        return place;
    }

    public static string Heading(PackStatus status) => status switch
    {
        PackStatus.Loaded => "Loaded",
        PackStatus.Rejected => "Rejected (not loaded)",
        PackStatus.Blocked => "Not loaded (a required pack failed)",
        PackStatus.Disabled => "Installed but not enabled",
        PackStatus.Missing => "Missing (in the load order, not installed)",
        _ => "Found but unusable",
    };

    static void WritePack(StringBuilder w, PackReport pack, bool withDiagnostics)
    {
        string version = pack.Version.Length > 0 ? " " + pack.Version : "";
        string place = Where(pack);
        w.Append($"  {pack.Id}{version}{(place.Length > 0 ? $"  [{place}]" : "")}\n");
        foreach (string reason in pack.Reasons)
            w.Append("    - ").Append(reason).Append('\n');
        if (!withDiagnostics)
            return;
        foreach (ContentDiagnostic d in pack.Diagnostics.Where(x => x.Severity != ContentSeverity.Note))
            w.Append("      ").Append(d.ToString().ReplaceLineEndings("\n").Replace("\n", "\n      ")).Append('\n');
    }
}
