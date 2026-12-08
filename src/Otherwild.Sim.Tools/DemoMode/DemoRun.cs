using System.Diagnostics;
using System.Globalization;
using System.Text.Json.Nodes;
using Otherwild.Content;
using Otherwild.Sim.Actors;
using Otherwild.Sim.ContentIntegration;
using Otherwild.Sim.Core;
using Otherwild.Sim.Events;
using Otherwild.Sim.Snapshots;
using Otherwild.Sim.World;
using Otherwild.Sim.World.Generation;

namespace Otherwild.Sim.DemoMode;

/// <summary>Where a run's line files go (any may be null): events.jsonl, decisions.jsonl and vitals.csv.</summary>
public sealed record DemoRunOutput(TextWriter? Events = null, TextWriter? Decisions = null, TextWriter? Vitals = null)
{
    public static readonly DemoRunOutput None = new();
}

/// <summary>
/// One demo run, for runs.csv and summary.json: the setup, how it ended, and what happened, counted from the ledger and
/// the bot. <see cref="Save"/> holds the end state when saves are kept.
/// </summary>
public sealed record DemoRunResult
{
    public required int Run { get; init; }
    public required uint IslandSeed { get; init; }
    public required ulong RunSeed { get; init; }
    public required string Personality { get; init; }
    public required string Character { get; init; }
    public required string Difficulty { get; init; }
    public required string Bot { get; init; }
    public required bool AllSeeing { get; init; }
    public required string Start { get; init; }
    public required DemoOutcome Outcome { get; init; }

    /// <summary>The cause of death, the route taken, or "day limit".</summary>
    public required string CauseOrRoute { get; init; }

    public required double HoursSurvived { get; init; }
    public int Actions { get; init; }
    public double DistanceM { get; init; }
    public int SitesFound { get; init; }
    public int FeaturesFound { get; init; }
    public int CellsSeen { get; init; }
    public int ItemsGathered { get; init; }
    public int RecipesMade { get; init; }
    public int Cooked { get; init; }
    public int Boiled { get; init; }
    public int Repairs { get; init; }
    public int GearBroken { get; init; }
    public int GearFailures { get; init; }
    public int PitsDug { get; init; }

    /// <summary>Bottles and canteens filled from a stream or pool.</summary>
    public int WaterFills { get; init; }

    /// <summary>Spots of fresh water the bot remembered at the end (D2).</summary>
    public int KnownWater { get; init; }

    /// <summary>Resource sources the bot remembered at the end (D2).</summary>
    public int KnownSources { get; init; }
    public int FiresLit { get; init; }
    public int JobsStarted { get; init; }
    public int JobsDone { get; init; }
    public int JobsCancelled { get; init; }
    public int YellowInjuries { get; init; }
    public int RedInjuries { get; init; }
    public int WorstThirst { get; init; }
    public int WorstHunger { get; init; }
    public int WorstSleep { get; init; }
    public double HoursAsleep { get; init; }

    /// <summary>Share of the run on each drive's plans (survival, exploration, missions, extraction), 0 to 1.</summary>
    public required IReadOnlyList<double> DriveShares { get; init; }

    public int Decisions { get; init; }
    public int PlansFailed { get; init; }
    public int Interruptions { get; init; }

    /// <summary>How plans ended other than done, with counts.</summary>
    public IReadOnlyDictionary<string, int> Endings { get; init; } = new Dictionary<string, int>();

    /// <summary>The radio (radio-01) was repaired to good: the debug extraction became a route.</summary>
    public bool RadioRepaired { get; init; }

    /// <summary>Wall-clock seconds the run took.</summary>
    public double WallSeconds { get; init; }

    /// <summary>The end state's hash: the same seeds and settings always give the same.</summary>
    public ulong StateHash { get; init; }

    /// <summary>The end state as a save (the survivor handed to a player), when saves are kept.</summary>
    public byte[]? Save { get; init; }

    /// <summary>Why the end state couldn't be saved, if it couldn't.</summary>
    public string? SaveProblem { get; init; }

    /// <summary>"died", "extracted", "timed out".</summary>
    public string OutcomeText => Outcome switch
    {
        DemoOutcome.Died => "died",
        DemoOutcome.Extracted => "extracted",
        _ => "timed out",
    };

    /// <summary>Game hours played per wall-clock second.</summary>
    public double Speed => WallSeconds > 0 ? HoursSurvived / WallSeconds : 0;

    /// <summary>The run's summary.json.</summary>
    public string ToJson()
    {
        var shares = new JsonObject();
        foreach (Drive drive in Enum.GetValues<Drive>())
            shares[drive.ToString().ToLowerInvariant()] = Math.Round(DriveShares[(int)drive], 4);
        var endings = new JsonObject();
        foreach (var (why, count) in Endings.OrderByDescending(e => e.Value).ThenBy(e => e.Key, StringComparer.Ordinal))
            endings[why] = count;
        var o = new JsonObject
        {
            ["run"] = Run,
            ["islandSeed"] = IslandSeed,
            ["runSeed"] = RunSeed.ToString(CultureInfo.InvariantCulture),
            ["personality"] = Personality,
            ["character"] = Character,
            ["difficulty"] = Difficulty,
            ["bot"] = Bot,
            ["allSeeing"] = AllSeeing,
            ["start"] = Start,
            ["outcome"] = OutcomeText,
            ["causeOrRoute"] = CauseOrRoute,
            ["hoursSurvived"] = Math.Round(HoursSurvived, 2),
            ["actions"] = Actions,
            ["distanceM"] = Math.Round(DistanceM, 1),
            ["sitesFound"] = SitesFound,
            ["featuresFound"] = FeaturesFound,
            ["cellsSeen"] = CellsSeen,
            ["itemsGathered"] = ItemsGathered,
            ["recipesMade"] = RecipesMade,
            ["cooked"] = Cooked,
            ["boiled"] = Boiled,
            ["repairs"] = Repairs,
            ["gearBroken"] = GearBroken,
            ["gearFailures"] = GearFailures,
            ["pitsDug"] = PitsDug,
            ["waterFills"] = WaterFills,
            ["knownWater"] = KnownWater,
            ["knownSources"] = KnownSources,
            ["firesLit"] = FiresLit,
            ["jobsStarted"] = JobsStarted,
            ["jobsDone"] = JobsDone,
            ["jobsCancelled"] = JobsCancelled,
            ["yellowInjuries"] = YellowInjuries,
            ["redInjuries"] = RedInjuries,
            ["worstThirst"] = WorstThirst,
            ["worstHunger"] = WorstHunger,
            ["worstSleep"] = WorstSleep,
            ["hoursAsleep"] = Math.Round(HoursAsleep, 2),
            ["driveShares"] = shares,
            ["decisions"] = Decisions,
            ["plansFailed"] = PlansFailed,
            ["interruptions"] = Interruptions,
            ["endings"] = endings,
            ["radioRepaired"] = RadioRepaired,
            ["wallSeconds"] = Math.Round(WallSeconds, 2),
            ["gameHoursPerSecond"] = Math.Round(Speed, 2),
            ["stateHash"] = StateHash.ToString("X16", CultureInfo.InvariantCulture),
            ["saveProblem"] = SaveProblem,
        };
        return o.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
    }
}

/// <summary>
/// Plays one demo run headless (D0): the island expedition started as the game starts one, on the batch's island and
/// the run's own seed, the survivor (character and kit) played by the chosen bot, the window following them, to their
/// death, an extraction, or the day limit. Every committed event can go to events.jsonl, each decision to
/// decisions.jsonl and each game hour's vitals to vitals.csv. Until P7's routes, the debug extraction becomes a route
/// once the radio is repaired to good (decided 2 Dec). Runs share nothing but the island (read-only and thread-safe),
/// so they can go in parallel.
/// </summary>
public static class DemoRun
{
    /// <summary>The route the debug extraction counts as, once the radio is repaired.</summary>
    public const string DebugRoute = "debug extraction (after the radio)";

    /// <summary>A run's seed: from the island's seed and the run's number (from 1), as text "&lt;island&gt;:&lt;run&gt;".</summary>
    public static ulong RunSeed(uint islandSeed, int run) =>
        StateHasher.HashString(string.Create(CultureInfo.InvariantCulture, $"{islandSeed}:{run}"));

    /// <summary>
    /// Where a run lands, in island metres, and in words: <c>camp</c>, the beach by the coastal service yard where the
    /// slice's driftwood lies (the yard's south side if the island has no such beach); <c>yard</c>, just outside the
    /// yard; or <c>x,y</c>.
    /// </summary>
    public static (double X, double Y, string Words) Landing(IslandWorld world, ContentRegistry content, string start)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(content);
        string key = (start ?? "camp").Trim().ToLowerInvariant();
        Site? yard = world.Works.Sites.FirstOrDefault(s => s.Kind == "yard");
        if (key == "camp")
        {
            SourceInstance? camp = SourcePlan.Build(world, content).All
                .FirstOrDefault(s => s.Id.EndsWith(":source.SRC-006:0", StringComparison.Ordinal));
            if (camp is not null)
                return (camp.AnchorX, camp.AnchorY, "the beach camp by the coastal service yard");
            key = "yard";
        }
        if (key == "yard")
        {
            if (yard is null)
                throw new ArgumentException("This island has no coastal service yard; give the start as x,y.");
            return (yard.X, yard.Y + yard.R + 6, "outside the coastal service yard");
        }
        string[] parts = key.Split(',', StringSplitOptions.TrimEntries);
        if (parts.Length == 2
            && double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double x)
            && double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double y))
            return (x, y, string.Create(CultureInfo.InvariantCulture, $"{x:0},{y:0}"));
        throw new ArgumentException($"Unknown start '{start}'; use camp, yard or x,y (island metres).");
    }

    /// <summary>The character of a run: the settings' spec, a new random roll from the run's seed, or the default.</summary>
    public static CharacterSpec CharacterFor(DemoSettings settings, int run)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (settings.RandomCharacter)
            return CharacterSpec.Random(new Rng(RunSeed(settings.IslandSeed, run)).Fork("demo:character"), settings.Difficulty, run);
        return settings.Character ?? CharacterSpec.Default;
    }

    /// <summary>
    /// Plays run <paramref name="run"/> (from 1) of a batch on an island generated from the settings' seed and scale.
    /// <paramref name="world"/> may be shared between runs; everything else is the run's own.
    /// </summary>
    public static DemoRunResult Play(ContentRegistry content, IslandWorld world, DemoSettings settings, int run, DemoRunOutput? output = null)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(settings);
        DemoRunOutput files = output ?? DemoRunOutput.None;
        var clock = Stopwatch.StartNew();
        ulong runSeed = RunSeed(settings.IslandSeed, run);
        Personality personality = Personalities.ForRun(settings.Chosen, run);
        CharacterSpec character = CharacterFor(settings, run);
        var (landX, landY, landWords) = Landing(world, content, settings.Start);

        var session = new WorldSession(content);
        var tally = new DemoTally();
        using IDisposable ledger = session.Observe(ObserverStage.Presentation, e =>
        {
            tally.Add(e);
            if (files.Events is { } events && (settings.AllEvents || e.Type != ActorActedPayload.TypeName))
                events.WriteLine(DemoLog.EventLine(e));
        });

        SurvivorBot? bot = null;
        IActorController controller;
        if (settings.Bot == DemoBot.Wait)
            controller = new WaitingBot();
        else
        {
            PersonalityProfile profile = Personalities.Of(personality).Jittered(new Rng(runSeed).Fork("demo:personality"));
            Action<DecisionRecord>? trace = files.Decisions is { } decisions ? line => decisions.WriteLine(line.ToJsonLine()) : null;
            bot = new SurvivorBot(profile, (landX, landY), settings.AllSeeing, trace);
            controller = bot;
        }

        var chunker = new IslandChunker(world);
        Simulation sim = IslandExpedition.Start(session, world, chunker,
            new IslandStart(landX, landY, runSeed, settings.StartHour), controller, FeatureIndex.Build(world), character.ToLoadout());
        IslandWindow window = session.Island ?? throw new InvalidOperationException("The expedition has no island window.");
        Actor survivor = sim.Actors.First(a => ReferenceEquals(a.Controller, controller));
        tally.Survivor = survivor;
        sim.UseNeeds(survivor); // hunger, thirst, sleep, pain and breath, as the game gives the player

        long limit = settings.LimitTicks;
        long nextHour = WorldClock.TicksPerGameHour;
        int hour = 0;
        files.Vitals?.WriteLine(DemoLog.VitalsHeader);
        files.Vitals?.WriteLine(DemoLog.VitalsRow(hour, sim, survivor, bot?.CurrentGoal));
        double distance = 0;
        long asleepTicks = 0;
        var (px, py) = IslandPlace(sim, survivor);
        while (!survivor.IsGone && sim.CurrentTick < limit)
        {
            long before = sim.CurrentTick;
            bool asleep = survivor.Needs is { Asleep: true };
            StepResult result = sim.Step();
            if (result is StepResult.Idle or StepResult.AwaitingInput)
                break;
            if (asleep)
                asleepTicks += sim.CurrentTick - before;
            if (!survivor.IsGone)
                window.Follow(sim, survivor);
            var (nx, ny) = IslandPlace(sim, survivor);
            distance += Math.Sqrt((nx - px) * (nx - px) + (ny - py) * (ny - py));
            (px, py) = (nx, ny);
            if (bot is not null)
            {
                if (tally.RadioRepaired && !bot.KnownRoutes.Contains(DebugRoute))
                    bot.LearnRoute(DebugRoute);
                if (bot.RequestedRoute is { } route && !survivor.IsGone)
                    sim.Extract(survivor, route);
            }
            while (sim.CurrentTick >= nextHour && nextHour <= limit)
            {
                hour++;
                nextHour += WorldClock.TicksPerGameHour;
                files.Vitals?.WriteLine(DemoLog.VitalsRow(hour, sim, survivor, bot?.CurrentGoal));
            }
        }

        DemoOutcome outcome;
        string causeOrRoute;
        long end;
        if (survivor.IsDead)
        {
            outcome = DemoOutcome.Died;
            causeOrRoute = survivor.Health.DeathCause ?? "unknown";
            end = survivor.Health.DiedTick;
        }
        else if (survivor.HasEscaped)
        {
            outcome = DemoOutcome.Extracted;
            causeOrRoute = survivor.EscapedVia?.Name ?? "unknown";
            end = survivor.EscapedTick ?? sim.CurrentTick;
        }
        else
        {
            outcome = DemoOutcome.TimedOut;
            causeOrRoute = "day limit";
            end = Math.Min(sim.CurrentTick, limit);
        }
        bot?.Close(sim, end, outcome == DemoOutcome.TimedOut ? "the run timed out" : outcome == DemoOutcome.Died ? "died" : "left the island");

        byte[]? save = null;
        string? saveProblem = null;
        if (settings.KeepSaves)
        {
            try
            {
                // the bot isn't a mind a save keeps: the survivor is handed to a player, so the save opens in Godot
                sim.SetController(survivor, new PlayerController());
                save = ExpeditionSnapshot.Save(session);
            }
            catch (Exception problem) when (problem is InvalidOperationException or NotSupportedException or ArgumentException)
            {
                saveProblem = problem.Message;
            }
        }

        double[] shares = new double[4];
        if (bot is not null)
        {
            long total = bot.DriveTicks.Sum();
            for (int i = 0; i < shares.Length; i++)
                shares[i] = total > 0 ? bot.DriveTicks[i] / (double)total : 0;
        }
        clock.Stop();
        return new DemoRunResult
        {
            Run = run,
            IslandSeed = settings.IslandSeed,
            RunSeed = runSeed,
            Personality = settings.Bot == DemoBot.Wait ? "none" : personality.Key(),
            Character = character.Describe(),
            Difficulty = settings.Difficulty.ToString().ToLowerInvariant(),
            Bot = settings.Bot.ToString().ToLowerInvariant(),
            AllSeeing = settings.AllSeeing,
            Start = landWords,
            Outcome = outcome,
            CauseOrRoute = causeOrRoute,
            HoursSurvived = end / (double)WorldClock.TicksPerGameHour,
            Actions = tally.Actions,
            DistanceM = distance,
            SitesFound = tally.SitesFound,
            FeaturesFound = tally.FeaturesFound,
            CellsSeen = sim.Knowledge(survivor)?.SeenCount ?? 0,
            ItemsGathered = tally.ItemsGathered,
            RecipesMade = tally.RecipesMade,
            Cooked = tally.Cooked,
            Boiled = tally.Boiled,
            Repairs = tally.Repairs,
            GearBroken = tally.GearBroken,
            GearFailures = tally.GearFailures,
            PitsDug = tally.PitsDug,
            WaterFills = tally.WaterFills,
            KnownWater = bot?.KnownWater ?? 0,
            KnownSources = bot?.KnownSources ?? 0,
            FiresLit = tally.FiresLit,
            JobsStarted = tally.JobsStarted,
            JobsDone = tally.JobsDone,
            JobsCancelled = tally.JobsCancelled,
            YellowInjuries = tally.YellowInjuries,
            RedInjuries = tally.RedInjuries,
            WorstThirst = tally.Worst(NeedKind.Thirst),
            WorstHunger = tally.Worst(NeedKind.Hunger),
            WorstSleep = tally.Worst(NeedKind.Sleep),
            HoursAsleep = asleepTicks / (double)WorldClock.TicksPerGameHour,
            DriveShares = shares,
            Decisions = bot?.Decisions ?? 0,
            PlansFailed = bot?.PlansFailed ?? 0,
            Interruptions = bot?.Interruptions ?? 0,
            Endings = bot is null ? new Dictionary<string, int>() : new Dictionary<string, int>(bot.Endings),
            RadioRepaired = tally.RadioRepaired,
            WallSeconds = clock.Elapsed.TotalSeconds,
            StateHash = sim.ComputeStateHash(),
            Save = save,
            SaveProblem = saveProblem,
        };
    }

    private static (double X, double Y) IslandPlace(Simulation sim, Actor actor)
    {
        var (ox, oy) = sim.IslandOrigin;
        return (ox + actor.Position.X + 0.5, oy + actor.Position.Y + 0.5);
    }
}

/// <summary>Counts what happened in a run from its committed events: the survivor's, and the world's jobs and repairs.</summary>
internal sealed class DemoTally
{
    private readonly int[] _worst = new int[Enum.GetValues<NeedKind>().Length];

    /// <summary>The survivor, once they're on the island (events before that are counted as theirs).</summary>
    public Actor? Survivor { get; set; }

    public int Actions { get; private set; }
    public int SitesFound { get; private set; }
    public int FeaturesFound { get; private set; }
    public int ItemsGathered { get; private set; }
    public int RecipesMade { get; private set; }
    public int Cooked { get; private set; }
    public int Boiled { get; private set; }
    public int Repairs { get; private set; }
    public int GearBroken { get; private set; }
    public int GearFailures { get; private set; }
    public int PitsDug { get; private set; }
    public int WaterFills { get; private set; }
    public int FiresLit { get; private set; }
    public int JobsStarted { get; private set; }
    public int JobsDone { get; private set; }
    public int JobsCancelled { get; private set; }
    public int YellowInjuries { get; private set; }
    public int RedInjuries { get; private set; }

    /// <summary>The radio was repaired to good (the debug extraction's condition until P7).</summary>
    public bool RadioRepaired { get; private set; }

    /// <summary>The worst stage a need reached.</summary>
    public int Worst(NeedKind need) => _worst[(int)need];

    private bool Theirs(Actor? who) => Survivor is null || who is null || ReferenceEquals(who, Survivor);

    public void Add(SimEvent e)
    {
        switch (e.Payload)
        {
            case ActorActedPayload acted when Theirs(acted.Actor):
                Actions++;
                break;
            case SiteFoundPayload site when Theirs(site.Actor):
                SitesFound++;
                break;
            case FeatureFoundPayload feature when Theirs(feature.Actor):
                FeaturesFound++;
                break;
            case ResourceGatheredPayload gathered when Theirs(gathered.Actor):
                ItemsGathered += gathered.Yield.Sum(y => y.Count);
                break;
            case RecipeMadePayload made when Theirs(made.Actor):
                RecipesMade++;
                break;
            case JobStartedPayload started when Theirs(started.Actor):
                JobsStarted++;
                break;
            case JobCompletedPayload completed:
                JobsDone++;
                if (completed.Job.Recipe.Handler == "process.boil")
                    Boiled++;
                else if (completed.Job.Station.StartsWith("pit:", StringComparison.Ordinal))
                    Cooked++;
                break;
            case JobCancelledPayload cancelled when Theirs(cancelled.Actor):
                JobsCancelled++;
                break;
            case ItemRepairedPayload repaired:
                Repairs++;
                if (repaired.Item.Kind == OtherwildItems.Radio && repaired.Item.Band == ConditionBand.Good)
                    RadioRepaired = true;
                break;
            case GearBrokePayload broke when Theirs(broke.Actor):
                GearBroken++;
                break;
            case GearFailedPayload failed when Theirs(failed.Actor):
                GearFailures++;
                break;
            case FirePitDugPayload dug when Theirs(dug.Actor):
                PitsDug++;
                break;
            case WaterFilledPayload filled when Theirs(filled.Actor):
                WaterFills++;
                break;
            case KindledPayload kindled when kindled.Caught && Theirs(kindled.Actor):
                FiresLit++;
                break;
            case ActorInjuredPayload injured when Theirs(injured.Actor):
                if (injured.Severity == Injuries.Severity.Yellow)
                    YellowInjuries++;
                else if (injured.Severity == Injuries.Severity.Red)
                    RedInjuries++;
                break;
            case NeedChangedPayload need when Theirs(need.Actor):
                _worst[(int)need.Need] = Math.Max(_worst[(int)need.Need], need.Stage);
                break;
        }
    }
}
