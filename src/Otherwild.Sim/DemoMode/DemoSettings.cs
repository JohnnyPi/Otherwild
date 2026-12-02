using Otherwild.Sim.Campaigns;

namespace Otherwild.Sim.DemoMode;

/// <summary>Which mind plays the survivor.</summary>
public enum DemoBot : byte
{
    /// <summary>The demo bot (<see cref="SurvivorBot"/>).</summary>
    Survivor,

    /// <summary>Waits a game minute a turn (<see cref="WaitingBot"/>): the world alone, for timing and the files (D0).</summary>
    Wait,
}

/// <summary>How a demo run ended.</summary>
public enum DemoOutcome : byte
{
    Died,
    Extracted,
    TimedOut,
}

/// <summary>
/// How a demo batch is set up: the island, how many runs, which personality (or each in turn), the character, the
/// difficulty, how many game days a run may last, all-seeing or not, where the survivor lands, and whether end saves are
/// kept. Every run of a batch plays the same island; run N's seed is <see cref="DemoRun.RunSeed"/>(island, N), so any run
/// can be played again exactly.
/// </summary>
public sealed record DemoSettings
{
    /// <summary>The island's seed (Crosswake Island's default is 7).</summary>
    public uint IslandSeed { get; init; } = 7;

    /// <summary>The island's scale, percent (100 since 22 Nov).</summary>
    public double Scale { get; init; } = 100;

    public int Runs { get; init; } = 1;

    /// <summary>The personality of every run, or null for <c>mixed</c> (each in turn).</summary>
    public Personality? Chosen { get; init; } = Personality.Explorer;

    /// <summary>The character every run plays (a spec file, read by the caller); null for the default, unless <see cref="RandomCharacter"/>.</summary>
    public CharacterSpec? Character { get; init; }

    /// <summary>Roll a new character for every run, within the difficulty's budget.</summary>
    public bool RandomCharacter { get; init; }

    public CampaignDifficulty Difficulty { get; init; } = CampaignDifficulty.Normal;

    /// <summary>A run that's still going after this many game days ends, timed out.</summary>
    public int Days { get; init; } = 7;

    /// <summary>A limit in game hours instead of <see cref="Days"/> (short runs for tests), or null.</summary>
    public int? Hours { get; init; }

    /// <summary>The limit in ticks: <see cref="Hours"/> if given, else <see cref="Days"/>.</summary>
    public long LimitTicks => Hours is { } hours
        ? Math.Max(1, hours) * World.WorldClock.TicksPerGameHour
        : Math.Max(1, Days) * World.WorldClock.TicksPerGameDay;

    /// <summary>The bot may read the world directly (decided 2 Dec: a toggle at setup, off by default, marked in the report).</summary>
    public bool AllSeeing { get; init; }

    /// <summary>Where the survivor lands: <c>camp</c> (the beach camp by the coastal service yard), <c>yard</c>, or <c>x,y</c> in island metres.</summary>
    public string Start { get; init; } = "camp";

    /// <summary>The hour of the first morning.</summary>
    public int StartHour { get; init; } = 8;

    public DemoBot Bot { get; init; } = DemoBot.Survivor;

    /// <summary>Keep each run's end state as a save (the survivor handed to a player, so it opens in Godot).</summary>
    public bool KeepSaves { get; init; }

    /// <summary>Write every event to events.jsonl, the survivor's every turn (<c>actor.acted</c>) included; off, those are only counted.</summary>
    public bool AllEvents { get; init; }

    /// <summary>"explorer", or "mixed".</summary>
    public string PersonalityText => Chosen is { } p ? p.Key() : "mixed";

    /// <summary>"default", "random", or the spec's name.</summary>
    public string CharacterText => RandomCharacter ? "random" : Character?.Name ?? "default";
}
