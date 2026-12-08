using System.Globalization;
using System.Text;

namespace Otherwild.Sim.DemoMode;

/// <summary>What a batch was run with, for the report's header.</summary>
public sealed record DemoBatchInfo(DemoSettings Settings, string IslandName, DateTime Started, double WallSeconds, IReadOnlyList<string> Problems);

/// <summary>
/// A demo batch's files: runs.csv (one row per run), report.md (averages and spreads by personality, outcomes, causes of
/// death, why plans ended, the slowest and fastest runs) and the console summary; and the compare of two batches'
/// runs.csv, to see what moved after a change.
/// </summary>
public static class DemoReport
{
    private static readonly CultureInfo C = CultureInfo.InvariantCulture;

    private sealed record Column(string Name, Func<DemoRunResult, string> Text, Func<DemoRunResult, double>? Number = null);

    private static Column Num(string name, Func<DemoRunResult, double> number, string format = "0.##") =>
        new(name, r => number(r).ToString(format, C), number);

    private static readonly Column[] Columns =
    [
        new("run", r => r.Run.ToString(C)),
        new("island_seed", r => r.IslandSeed.ToString(C)),
        new("run_seed", r => r.RunSeed.ToString(C)),
        new("personality", r => r.Personality),
        new("character", r => DemoLog.Csv(r.Character)),
        new("difficulty", r => r.Difficulty),
        new("bot", r => r.Bot),
        new("all_seeing", r => r.AllSeeing ? "yes" : "no"),
        new("outcome", r => r.OutcomeText),
        new("cause_or_route", r => DemoLog.Csv(r.CauseOrRoute)),
        Num("hours_survived", r => r.HoursSurvived),
        Num("actions", r => r.Actions),
        Num("distance_m", r => r.DistanceM, "0"),
        Num("sites_found", r => r.SitesFound),
        Num("features_found", r => r.FeaturesFound),
        Num("cells_seen", r => r.CellsSeen),
        Num("items_gathered", r => r.ItemsGathered),
        Num("recipes_made", r => r.RecipesMade),
        Num("cooked", r => r.Cooked),
        Num("boiled", r => r.Boiled),
        Num("repairs", r => r.Repairs),
        Num("gear_broken", r => r.GearBroken),
        Num("gear_failures", r => r.GearFailures),
        Num("pits_dug", r => r.PitsDug),
        Num("water_fills", r => r.WaterFills),
        Num("water_known", r => r.KnownWater),
        Num("sources_known", r => r.KnownSources),
        Num("fires_lit", r => r.FiresLit),
        Num("jobs_started", r => r.JobsStarted),
        Num("jobs_done", r => r.JobsDone),
        Num("jobs_cancelled", r => r.JobsCancelled),
        Num("yellow_injuries", r => r.YellowInjuries),
        Num("red_injuries", r => r.RedInjuries),
        Num("worst_thirst", r => r.WorstThirst),
        Num("worst_hunger", r => r.WorstHunger),
        Num("worst_sleep", r => r.WorstSleep),
        Num("hours_asleep", r => r.HoursAsleep),
        Num("share_survival", r => r.DriveShares[(int)Drive.Survival], "0.###"),
        Num("share_exploration", r => r.DriveShares[(int)Drive.Exploration], "0.###"),
        Num("share_missions", r => r.DriveShares[(int)Drive.Missions], "0.###"),
        Num("share_extraction", r => r.DriveShares[(int)Drive.Extraction], "0.###"),
        Num("decisions", r => r.Decisions),
        Num("plans_failed", r => r.PlansFailed),
        Num("interruptions", r => r.Interruptions),
        new("radio_repaired", r => r.RadioRepaired ? "yes" : "no"),
        Num("wall_seconds", r => r.WallSeconds),
        Num("game_hours_per_second", r => r.Speed),
    ];

    /// <summary>runs.csv: a header, then one row per run in run order.</summary>
    public static string Csv(IEnumerable<DemoRunResult> results)
    {
        var sb = new StringBuilder();
        sb.Append(string.Join(",", Columns.Select(c => c.Name))).Append('\n');
        foreach (DemoRunResult r in results.OrderBy(r => r.Run))
            sb.Append(string.Join(",", Columns.Select(c => c.Text(r)))).Append('\n');
        return sb.ToString();
    }

    /// <summary>The run's folder name: run-001.</summary>
    public static string RunFolder(int run) => string.Create(C, $"run-{run:000}");

    /// <summary>report.md for a batch.</summary>
    public static string Markdown(IReadOnlyList<DemoRunResult> results, DemoBatchInfo info)
    {
        ArgumentNullException.ThrowIfNull(results);
        ArgumentNullException.ThrowIfNull(info);
        DemoSettings s = info.Settings;
        var sb = new StringBuilder();
        sb.Append("# Otherwild demo batch\n\n");
        sb.Append(string.Create(C, $"- **Island:** {info.IslandName}, seed {s.IslandSeed}, {s.Scale:0.#}% scale\n"));
        sb.Append(string.Create(C, $"- **Runs:** {results.Count} of up to {s.Days} game days, starting {s.StartHour:00}:00 at {Landing(results)}\n"));
        sb.Append($"- **Bot:** {s.Bot.ToString().ToLowerInvariant()}; **personality:** {s.PersonalityText}; **character:** {s.CharacterText}; **difficulty:** {s.Difficulty.ToString().ToLowerInvariant()}\n");
        sb.Append(s.AllSeeing
            ? "- **ALL-SEEING:** on. The bot read the world directly (threats where they are, sites it hadn't found); compare only with other all-seeing batches.\n"
            : "- **All-seeing:** off. The bot knew only what its survivor could.\n");
        sb.Append(string.Create(C, $"- **Started:** {info.Started:yyyy-MM-dd HH:mm}, {info.WallSeconds:0} s of wall time"));
        if (results.Count > 0)
            sb.Append(string.Create(C, $", {results.Average(r => r.Speed):0.#} game hours per second per run on average"));
        sb.Append("\n");
        foreach (string problem in info.Problems)
            sb.Append($"- **Problem:** {problem}\n");
        if (results.Count == 0)
            return sb.Append("\nNo runs finished.\n").ToString();

        sb.Append("\n## Outcomes\n\n| Personality | Runs | Died | Extracted | Timed out | Mean hours |\n|---|---:|---:|---:|---:|---:|\n");
        foreach (var party in ByPersonality(results))
        {
            sb.Append(string.Create(C, $"| {party.Key} | {party.Count()} | {party.Count(r => r.Outcome == DemoOutcome.Died)} | "
                + $"{party.Count(r => r.Outcome == DemoOutcome.Extracted)} | {party.Count(r => r.Outcome == DemoOutcome.TimedOut)} | "
                + $"{party.Average(r => r.HoursSurvived):0.#} |\n"));
        }

        var deaths = results.Where(r => r.Outcome == DemoOutcome.Died).GroupBy(r => r.CauseOrRoute)
            .OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal).ToList();
        sb.Append("\n## Causes of death\n\n");
        if (deaths.Count == 0)
            sb.Append("Nobody died.\n");
        foreach (var g in deaths)
            sb.Append(string.Create(C, $"- {g.Key}: {g.Count()}\n"));

        var routes = results.Where(r => r.Outcome == DemoOutcome.Extracted).GroupBy(r => r.CauseOrRoute).ToList();
        if (routes.Count > 0)
        {
            sb.Append("\n## Ways off the island\n\n");
            foreach (var g in routes.OrderByDescending(g => g.Count()))
                sb.Append(string.Create(C, $"- {g.Key}: {g.Count()}\n"));
        }

        foreach (var party in ByPersonality(results))
        {
            var runs = party.ToList();
            sb.Append($"\n## {Capital(party.Key)}\n\n| Measure | Mean | Median | Min | Max |\n|---|---:|---:|---:|---:|\n");
            foreach (Column column in Columns)
            {
                if (column.Number is not { } number || column.Name is "run" or "wall_seconds")
                    continue;
                var values = runs.Select(number).OrderBy(v => v).ToList();
                sb.Append(string.Create(C, $"| {column.Name.Replace('_', ' ')} | {values.Average():0.##} | {Median(values):0.##} | {values[0]:0.##} | {values[^1]:0.##} |\n"));
            }
        }

        var endings = results.SelectMany(r => r.Endings).GroupBy(e => e.Key)
            .Select(g => (Why: g.Key, Count: g.Sum(e => e.Value))).OrderByDescending(e => e.Count).ThenBy(e => e.Why, StringComparer.Ordinal).Take(12).ToList();
        sb.Append("\n## Why plans ended early\n\nThe most common reasons a goal was dropped (from the decision traces), over all runs.\n\n");
        if (endings.Count == 0)
            sb.Append("Every plan finished.\n");
        foreach (var (why, count) in endings)
            sb.Append(string.Create(C, $"- {why}: {count}\n"));

        var byLength = results.OrderBy(r => r.HoursSurvived).ThenBy(r => r.Run).ToList();
        sb.Append("\n## Shortest and longest runs\n\n");
        foreach (DemoRunResult r in byLength.Take(3).Concat(byLength.Skip(Math.Max(3, byLength.Count - 3))).Distinct())
        {
            sb.Append(string.Create(C, $"- [{RunFolder(r.Run)}]({RunFolder(r.Run)}/summary.json): {r.Personality}, {r.OutcomeText} "
                + $"({r.CauseOrRoute}) after {r.HoursSurvived:0.#} game hours\n"));
        }
        return sb.ToString();
    }

    /// <summary>A few lines for the console: outcomes by personality.</summary>
    public static string ConsoleSummary(IReadOnlyList<DemoRunResult> results)
    {
        var sb = new StringBuilder();
        foreach (var party in ByPersonality(results))
        {
            sb.Append(string.Create(C, $"  {party.Key,-10} {party.Count(),3} runs: {party.Count(r => r.Outcome == DemoOutcome.Died)} died, "
                + $"{party.Count(r => r.Outcome == DemoOutcome.Extracted)} extracted, {party.Count(r => r.Outcome == DemoOutcome.TimedOut)} timed out; "
                + $"mean {party.Average(r => r.HoursSurvived):0.#} game hours, {party.Average(r => r.Speed):0.#} game hours/s\n"));
        }
        return sb.ToString();
    }

    /// <summary>
    /// What moved between two batches (before and after a change, say): for each personality in both, each measure's
    /// mean in A and B and the change, and the outcome counts. Reads two runs.csv files' text.
    /// </summary>
    public static string Compare(string csvA, string csvB, string nameA, string nameB)
    {
        var a = ReadCsv(csvA);
        var b = ReadCsv(csvB);
        var sb = new StringBuilder();
        sb.Append($"# Otherwild demo compare\n\n- **A:** {nameA} ({a.Count} runs)\n- **B:** {nameB} ({b.Count} runs)\n");
        var personalities = a.Select(r => r["personality"]).Intersect(b.Select(r => r["personality"])).OrderBy(p => p, StringComparer.Ordinal).ToList();
        if (personalities.Count == 0)
            return sb.Append("\nThe batches share no personality to compare.\n").ToString();
        string[] outcomes = ["died", "extracted", "timed out"];
        foreach (string p in personalities)
        {
            var ra = a.Where(r => r["personality"] == p).ToList();
            var rb = b.Where(r => r["personality"] == p).ToList();
            sb.Append(string.Create(C, $"\n## {Capital(p)} ({ra.Count} vs {rb.Count} runs)\n\n"));
            sb.Append("| Outcome | A | B |\n|---|---:|---:|\n");
            foreach (string o in outcomes)
                sb.Append(string.Create(C, $"| {o} | {ra.Count(r => r["outcome"] == o)} | {rb.Count(r => r["outcome"] == o)} |\n"));
            sb.Append("\n| Measure | Mean A | Mean B | Change |\n|---|---:|---:|---:|\n");
            foreach (Column column in Columns)
            {
                if (column.Number is null || column.Name is "run" or "wall_seconds" or "game_hours_per_second")
                    continue;
                double ma = Mean(ra, column.Name), mb = Mean(rb, column.Name);
                if (double.IsNaN(ma) && double.IsNaN(mb))
                    continue;
                string change = double.IsNaN(ma) || double.IsNaN(mb) ? "" : (mb - ma).ToString("+0.##;-0.##;0", C);
                sb.Append(string.Create(C, $"| {column.Name.Replace('_', ' ')} | {ma:0.##} | {mb:0.##} | {change} |\n"));
            }
        }
        return sb.ToString();
    }

    private static List<Dictionary<string, string>> ReadCsv(string text)
    {
        var lines = text.Replace("\r\n", "\n").Split('\n', StringSplitOptions.RemoveEmptyEntries);
        if (lines.Length == 0)
            return new List<Dictionary<string, string>>();
        List<string> header = DemoLog.SplitCsv(lines[0]);
        var rows = new List<Dictionary<string, string>>();
        foreach (string line in lines.Skip(1))
        {
            List<string> fields = DemoLog.SplitCsv(line);
            var row = new Dictionary<string, string>(StringComparer.Ordinal);
            for (int i = 0; i < header.Count; i++)
                row[header[i]] = i < fields.Count ? fields[i] : "";
            if (!row.ContainsKey("personality"))
                row["personality"] = "";
            if (!row.ContainsKey("outcome"))
                row["outcome"] = "";
            rows.Add(row);
        }
        return rows;
    }

    private static double Mean(List<Dictionary<string, string>> rows, string column)
    {
        var values = rows.Select(r => r.TryGetValue(column, out string? text)
                && double.TryParse(text, NumberStyles.Float, C, out double v) ? v : double.NaN)
            .Where(v => !double.IsNaN(v)).ToList();
        return values.Count == 0 ? double.NaN : values.Average();
    }

    private static IEnumerable<IGrouping<string, DemoRunResult>> ByPersonality(IEnumerable<DemoRunResult> results) =>
        results.GroupBy(r => r.Personality).OrderBy(g => PersonalityOrder(g.Key)).ThenBy(g => g.Key, StringComparer.Ordinal);

    private static int PersonalityOrder(string key) => Personalities.Parse(key) is { } p ? (int)p : int.MaxValue;

    private static double Median(List<double> sorted) =>
        sorted.Count % 2 == 1 ? sorted[sorted.Count / 2] : (sorted[sorted.Count / 2 - 1] + sorted[sorted.Count / 2]) / 2;

    private static string Capital(string text) => text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];

    private static string Landing(IReadOnlyList<DemoRunResult> results) => results.Count > 0 ? results[0].Start : "the landing";
}
