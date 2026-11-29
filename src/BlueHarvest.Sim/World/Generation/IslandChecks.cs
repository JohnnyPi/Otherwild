using System.Globalization;

namespace BlueHarvest.Sim.World.Generation;

/// <summary>What failing a check means: Fail rejects the seed, Warn only reports it (decision 4).</summary>
public enum CheckSeverity : byte
{
    Fail,
    Warn,
}

/// <summary>
/// What a check can read. Later steps append fields with defaults (escapes in P7, safe zones in P12), so existing checks
/// keep working. Program: the site program's measures (P4e); the program checks pass when it is null.
/// </summary>
public sealed record IslandCheckContext(IslandStats Stats, IslandReach Reach, SiteProgramMeasures? Program = null);

/// <summary>One rule: Test returns null when the island passes, or a short reason when it doesn't.</summary>
public sealed record IslandCheck(string Key, string Name, CheckSeverity Severity, Func<IslandCheckContext, string?> Test);

/// <summary>A check the island didn't pass, and why.</summary>
public sealed record CheckResult(string Key, string Name, CheckSeverity Severity, string Reason)
{
    public override string ToString() => $"{Key}: {Reason}";
}

/// <summary>Every check an island didn't pass. It passes when nothing failed; warnings never reject it.</summary>
public sealed record IslandValidation(IReadOnlyList<CheckResult> Failures, IReadOnlyList<CheckResult> Warnings)
{
    public bool Passed => Failures.Count == 0;

    /// <summary>The failures in one line ("lowland 28% of dry land, need 30%; beach 9% of the coast, need 15%"), or "".</summary>
    public string FailureSummary => string.Join("; ", Failures.Select(f => f.Reason));

    /// <summary>The warnings in one line, or "".</summary>
    public string WarningSummary => string.Join("; ", Warnings.Select(f => f.Reason));
}

/// <summary>
/// Seed validation (step 24c): the rules a generated island must pass, as data. The step-24 thresholds were set on
/// 16 Nov 2026 from 200 seeds at the 75% base scale, with a margin below the worst seed seen, and re-checked on
/// 29 Nov 2026 at 100% (P4e): seeds 1–200 all stay inside them (land 26–37%, lowland 35.5% and up, beach 21.6% and up,
/// walkable 96.6% and up); only the islets warning fires (18 seeds, with 2–12 islets).
/// The site program's checks (P4e) follow them, from the island lab's P4a report: they read <see cref="SiteProgramMeasures"/>.
/// The runner, the explorer and later steps all read this one table; the island lab's checks.js has the same table.
/// </summary>
public static class IslandChecks
{
    /// <summary>The slowest Court–sector walk on foot that passes without a warning, hours.</summary>
    public const double TravelWarnHours = 20;

    /// <summary>Shipwreck beaches (<see cref="SiteProgramMeasures.Beaches"/>) a seed needs, walkable from the Court (P7a starts on one).</summary>
    public const int StartSitesMin = 3;

    /// <summary>At most this many outstations belong to one sector (P4.5).</summary>
    public const int OutstationsPerSectorMax = 2;

    /// <summary>Ley lines through the Court, and survey posts on them (D-10).</summary>
    public const int LeyLinesWanted = 4;

    /// <summary>Land as a share of the island frame (seen 26–37%).</summary>
    public const double LandMinShare = 0.22, LandMaxShare = 0.42;

    /// <summary>Dry land below <see cref="IslandStats.LowlandBelowM"/> (seen 36% and up).</summary>
    public const double LowlandMinShare = 0.30;

    /// <summary>Beach share of the main island's coast (decided: at least about 15%; seen 15.2% and up).</summary>
    public const double BeachMinShare = 0.15;

    /// <summary>Dry land that is walkable and joined to the main walkable ground (seen 95.9% and up).</summary>
    public const double WalkableConnectedMinShare = 0.93;

    /// <summary>Islets wanted by the design (seen 1–10).</summary>
    public const int IsletsMin = 3, IsletsMax = 8;

    public static IReadOnlyList<IslandCheck> All { get; } =
    [
        new IslandCheck("land", "Land", CheckSeverity.Fail, c =>
            c.Stats.LandFraction < LandMinShare || c.Stats.LandFraction > LandMaxShare
                ? $"land {P(c.Stats.LandFraction)} of the frame, need {P(LandMinShare)}–{P(LandMaxShare)}" : null),
        new IslandCheck("lowland", "Lowland", CheckSeverity.Fail, c =>
            c.Stats.LowlandShare < LowlandMinShare
                ? $"lowland {P(c.Stats.LowlandShare)} of dry land, need {P(LowlandMinShare)}" : null),
        new IslandCheck("beach", "Beach", CheckSeverity.Fail, c =>
            c.Stats.BeachShare < BeachMinShare
                ? $"beach {P(c.Stats.BeachShare)} of the coast, need {P(BeachMinShare)}" : null),
        new IslandCheck("walkable", "Walkable ground", CheckSeverity.Fail, c =>
            c.Stats.WalkableConnectedShare < WalkableConnectedMinShare
                ? $"walkable ground {P(c.Stats.WalkableConnectedShare)} of dry land, need {P(WalkableConnectedMinShare)}" : null),
        new IslandCheck("facilities", "Facilities", CheckSeverity.Fail, c => Missing(c.Stats, major: true)),
        new IslandCheck("facilities-minor", "Minor facilities short", CheckSeverity.Warn, c => Missing(c.Stats, major: false)),
        new IslandCheck("paddocks", "Paddocks", CheckSeverity.Fail, c =>
            c.Stats.PaddocksShort > 0 || c.Program is { RaptorPen: false }
                ? $"{c.Stats.PaddocksPlaced} of {c.Stats.PaddocksWanted} paddocks placed{(c.Program is { RaptorPen: false } ? ", no raptor pen" : "")}" : null),
        new IslandCheck("anchors", "Key-site routes", CheckSeverity.Fail, c => Routes(c.Reach)),
        new IslandCheck("rivers", "Rivers", CheckSeverity.Warn, c =>
            c.Stats.RiversToSea < c.Stats.Rivers || c.Stats.InlandPitCells > 0
                ? $"{c.Stats.Rivers - c.Stats.RiversToSea} rivers don't reach the sea, {c.Stats.InlandPitCells} inland pit cells" : null),
        new IslandCheck("islets", "Islets", CheckSeverity.Warn, c =>
            c.Stats.Islets < IsletsMin || c.Stats.Islets > IsletsMax
                ? $"{c.Stats.Islets} islets, the design asks for {IsletsMin}–{IsletsMax}" : null),

        // ---- the site program (P4e) ----
        new IslandCheck("sectors", "Sectors and the Court", CheckSeverity.Fail, c =>
            c.Program is { Missing.Count: > 0 } m ? "missing: " + string.Join(", ", m.Missing) : null),
        new IslandCheck("court-routes", "Court to every sector", CheckSeverity.Fail, c => CourtRoutes(c.Program)),
        new IslandCheck("travel", "Court–sector walks", CheckSeverity.Warn, c =>
            c.Program is { } m && m.SlowestCourtMinutes / 60 > TravelWarnHours
                ? $"slowest Court–sector walk {F1(m.SlowestCourtMinutes / 60)} h, over {TravelWarnHours.ToString(CultureInfo.InvariantCulture)} h" : null),
        new IslandCheck("start-sites", "Shipwreck beaches", CheckSeverity.Fail, c =>
            c.Program is { } m && m.StartSites < StartSitesMin ? $"{m.StartSites} shipwreck beaches, need {StartSitesMin}" : null),
        new IslandCheck("ruins", "Authored ruins", CheckSeverity.Fail, c =>
            c.Program is { } m && m.RuinsNotWalkable is { Count: > 0 } bad ? string.Join("; ", bad) : null),
        new IslandCheck("ruin-areas", "Ruins in their sector's area", CheckSeverity.Fail, c =>
            c.Program is { } m && m.RuinsOutOfArea is { Count: > 0 } far
                ? string.Join(", ", far) + " outside its sector's facility area and its neighbours" : null),
        new IslandCheck("outstations", "Outstations", CheckSeverity.Fail, c =>
            c.Program is { } m && (m.Outstations != m.OutstationsWanted || m.OutstationsMaxPerSector > OutstationsPerSectorMax)
                ? $"{m.Outstations} of {m.OutstationsWanted} placed, at most {m.OutstationsMaxPerSector} in a sector" : null),
        new IslandCheck("ley", "Ley lines", CheckSeverity.Fail, c =>
            c.Program is { } m && m.LeyLines < LeyLinesWanted ? $"{m.LeyLines} of {LeyLinesWanted} lines" : null),
        new IslandCheck("survey", "Survey posts", CheckSeverity.Warn, c =>
            c.Program is { } m && m.SurveyPosts < LeyLinesWanted ? $"{m.SurveyPosts} of {LeyLinesWanted} survey posts" : null),
        new IslandCheck("adm", "Central Administration's footprint", CheckSeverity.Fail, c => Adm(c.Program)),
        new IslandCheck("placement", "Site placement", CheckSeverity.Fail, c =>
            c.Program is { Placement.Count: > 0 } m ? string.Join("; ", m.Placement) : null),
    ];

    /// <summary>Runs every check.</summary>
    public static IslandValidation Run(IslandCheckContext context)
    {
        var failures = new List<CheckResult>();
        var warnings = new List<CheckResult>();
        foreach (IslandCheck check in All)
        {
            string? reason = check.Test(context);
            if (reason is null) continue;
            var result = new CheckResult(check.Key, check.Name, check.Severity, reason);
            (check.Severity == CheckSeverity.Fail ? failures : warnings).Add(result);
        }
        return new IslandValidation(failures, warnings);
    }

    /// <summary>
    /// Major kinds must be placed in full and minor kinds at least once (major: true, a Fail); a minor kind
    /// placed but short is only a Warn (major: false).
    /// </summary>
    private static string? Missing(IslandStats s, bool major)
    {
        var shortOf = s.Facilities.Where(f => f.Short > 0
            && (major ? f.Major || f.Placed == 0 : !f.Major && f.Placed > 0)).ToList();
        if (shortOf.Count == 0) return null;
        return string.Join(", ", shortOf.Select(f => $"{f.Name} {f.Placed} of {f.Wanted}")) + " placed";
    }

    private static string? Routes(IslandReach reach)
    {
        if (reach.FullyConnected) return null;
        var parts = new List<string>();
        if (reach.TunnelGaps > 0) parts.Add($"{reach.TunnelGaps} need a tunnel");
        if (reach.DeepGaps > 0) parts.Add($"{reach.DeepGaps} cross deep water");
        if (reach.GroundGaps > 0) parts.Add($"{reach.GroundGaps} have no ground or no route");
        return $"{reach.Gaps} of {reach.Routes.Count} key-site pairs can't be walked ({string.Join(", ", parts)})";
    }

    private static string? CourtRoutes(SiteProgramMeasures? m)
    {
        if (m is null) return null;
        var bad = m.CourtWalks.Where(w => w.Route.Status != RouteStatus.Ok).Select(w => $"{w.Sector} {w.Route.Status}").ToList();
        return bad.Count > 0 ? "Court to " + string.Join(", ", bad) : null;
    }

    private static string? Adm(SiteProgramMeasures? m)
    {
        if (m is null) return null;
        if (!m.HasAdm) return "no footprint";
        if (m.AdmWetCells == 0 && m.AdmUnder.Count == 0) return null;
        string under = m.AdmUnder.Count > 0 ? string.Join(", ", m.AdmUnder) : "no other compound";
        return $"footprint under {m.AdmWetCells} samples of sea or lake, and under {under}";
    }

    private static string F1(double v) => v.ToString("0.0", CultureInfo.InvariantCulture);

    private static string P(double share) => (100 * share).ToString("0.#", CultureInfo.InvariantCulture) + "%";
}
