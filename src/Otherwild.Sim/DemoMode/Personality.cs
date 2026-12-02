using Otherwild.Sim.Core;

namespace Otherwild.Sim.DemoMode;

/// <summary>What the demo bot weighs, in the order the design puts them: survival first, then exploration, missions, extraction.</summary>
public enum Drive : byte
{
    Survival,
    Exploration,
    Missions,
    Extraction,
}

/// <summary>The six demo personalities (decided 2 Dec). Character skills tweak them later (P8).</summary>
public enum Personality : byte
{
    /// <summary>Survival high, stays near where it landed, extracts once it safely can.</summary>
    Cautious,

    /// <summary>Exploration high: long walks, maps everything, even after dark.</summary>
    Explorer,

    /// <summary>Looting, crafting and repairs (the economy, D3).</summary>
    Tinkerer,

    /// <summary>Leads and objectives first (missions, D4).</summary>
    Mission,

    /// <summary>Extraction as soon as a route is known.</summary>
    Sprinter,

    /// <summary>Little fear, pushes through injuries.</summary>
    Reckless,
}

/// <summary>
/// A personality as numbers: a weight per drive, how much threats frighten it, how far from its landing it will wander,
/// how willing it is to walk in the dark, and how long it stays before taking a known way off the island. Each run
/// jitters the weights a little (seeded), so two explorers don't play alike.
/// </summary>
/// <param name="RiskAversion">Multiplies how urgent a threat feels: above 1 flees sooner and further.</param>
/// <param name="HomeRadiusM">How far from its landing it explores, in metres (infinity: anywhere).</param>
/// <param name="NightExplore">Exploration's weight after dark, as a share of its daytime weight.</param>
/// <param name="ExtractAfterHours">Game hours on the island before a known route is worth taking at full weight.</param>
/// <param name="WoundTolerance">How much less urgent a yellow wound or pain feels (0: not at all, 1: ignored until red).</param>
public sealed record PersonalityProfile(
    Personality Kind,
    double Survival,
    double Exploration,
    double Missions,
    double Extraction,
    double RiskAversion,
    double HomeRadiusM,
    double NightExplore,
    double ExtractAfterHours,
    double WoundTolerance)
{
    /// <summary>The weight of a drive.</summary>
    public double Weight(Drive drive) => drive switch
    {
        Drive.Survival => Survival,
        Drive.Exploration => Exploration,
        Drive.Missions => Missions,
        Drive.Extraction => Extraction,
        _ => 0,
    };

    /// <summary>The share each weight may move either way per run.</summary>
    public const double JitterShare = 0.1;

    /// <summary>
    /// The profile with each weight and threshold moved by up to <see cref="JitterShare"/> either way, from the run's
    /// own stream: the same seed always gives the same profile.
    /// </summary>
    public PersonalityProfile Jittered(Rng rng)
    {
        ArgumentNullException.ThrowIfNull(rng);
        double J(double value) => value * (1 + (Personalities.Unit(rng) * 2 - 1) * JitterShare);
        return this with
        {
            Survival = J(Survival),
            Exploration = J(Exploration),
            Missions = J(Missions),
            Extraction = J(Extraction),
            RiskAversion = J(RiskAversion),
            HomeRadiusM = double.IsPositiveInfinity(HomeRadiusM) ? HomeRadiusM : J(HomeRadiusM),
            NightExplore = Math.Clamp(J(NightExplore), 0, 1),
            ExtractAfterHours = J(ExtractAfterHours),
            WoundTolerance = Math.Clamp(J(WoundTolerance), 0, 1),
        };
    }
}

/// <summary>The six profiles, their command-line names, and the batch's rotation for <c>mixed</c>.</summary>
public static class Personalities
{
    /// <summary>Every personality, in the order <c>mixed</c> rotates through them.</summary>
    public static IReadOnlyList<Personality> All { get; } = Enum.GetValues<Personality>();

    /// <summary>
    /// The base profile of a personality. Every number is a first guess. Survival always leads; a need in the red wins
    /// whatever the weights say (<see cref="SurvivorBot.RedUrgency"/>).
    /// </summary>
    public static PersonalityProfile Of(Personality personality) => personality switch
    {
        Personality.Cautious => new(personality, 1.0, 0.35, 0.45, 0.7, RiskAversion: 1.5, HomeRadiusM: 600, NightExplore: 0,
            ExtractAfterHours: 24, WoundTolerance: 0),
        Personality.Explorer => new(personality, 0.9, 1.0, 0.4, 0.25, RiskAversion: 0.9, HomeRadiusM: double.PositiveInfinity,
            NightExplore: 0.5, ExtractAfterHours: 120, WoundTolerance: 0.2),
        Personality.Tinkerer => new(personality, 0.95, 0.55, 0.8, 0.3, RiskAversion: 1.1, HomeRadiusM: 2500, NightExplore: 0.1,
            ExtractAfterHours: 96, WoundTolerance: 0.1),
        Personality.Mission => new(personality, 0.95, 0.5, 1.0, 0.45, RiskAversion: 1.0, HomeRadiusM: double.PositiveInfinity,
            NightExplore: 0.2, ExtractAfterHours: 72, WoundTolerance: 0.2),
        Personality.Sprinter => new(personality, 0.9, 0.5, 0.6, 1.0, RiskAversion: 1.0, HomeRadiusM: double.PositiveInfinity,
            NightExplore: 0.3, ExtractAfterHours: 0, WoundTolerance: 0.3),
        Personality.Reckless => new(personality, 0.7, 0.8, 0.7, 0.5, RiskAversion: 0.4, HomeRadiusM: double.PositiveInfinity,
            NightExplore: 0.8, ExtractAfterHours: 48, WoundTolerance: 0.7),
        _ => throw new ArgumentOutOfRangeException(nameof(personality)),
    };

    /// <summary>The command-line name: <c>cautious</c>, <c>explorer</c>, <c>tinkerer</c>, <c>mission</c>, <c>sprinter</c>, <c>reckless</c>.</summary>
    public static string Key(this Personality personality) => personality.ToString().ToLowerInvariant();

    /// <summary>A personality by its command-line name (case ignored), or null.</summary>
    public static Personality? Parse(string? key)
    {
        foreach (Personality p in All)
        {
            if (string.Equals(p.Key(), key?.Trim(), StringComparison.OrdinalIgnoreCase))
                return p;
        }
        return null;
    }

    /// <summary>The personality of a batch's run (from 1): the one chosen, or with <c>mixed</c> (null) each in turn.</summary>
    public static Personality ForRun(Personality? chosen, int run) => chosen ?? All[(Math.Max(1, run) - 1) % All.Count];

    /// <summary>A number in [0, 1) from a stream.</summary>
    internal static double Unit(Rng rng) => (rng.NextULong() >> 11) * (1.0 / (1UL << 53));
}
