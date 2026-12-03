using System.Globalization;
using System.Text.Json.Nodes;
using Otherwild.Sim.Actors;
using Otherwild.Sim.Ai;
using Otherwild.Sim.Core;
using Otherwild.Sim.Events;
using Otherwild.Sim.Perception;
using Otherwild.Sim.World;
using Otherwild.Sim.World.Generation;

namespace Otherwild.Sim.DemoMode;

/// <summary>A threat the bot has in mind: where it thinks it is (map tile), how worrying (0 to 100), and what it is.</summary>
internal readonly record struct BotThreat(TilePos At, int Worry, string What);

/// <summary>
/// What the bot knows at one decision: itself, its senses' threat, its own island map, and its place in island metres.
/// Built fresh for each turn.
/// </summary>
internal sealed class BotView
{
    public BotView(SurvivorBot bot, Actor self, Simulation sim, BotThreat? threat)
    {
        Bot = bot;
        Self = self;
        Sim = sim;
        Threat = threat;
    }

    public SurvivorBot Bot { get; }

    public Actor Self { get; }

    public Simulation Sim { get; }

    public BotThreat? Threat { get; }

    public long Now => Sim.CurrentTick;

    /// <summary>Where the survivor stands, in island metres (the middle of the tile).</summary>
    public (double X, double Y) Island
    {
        get
        {
            var (ox, oy) = Sim.IslandOrigin;
            return (ox + Self.Position.X + 0.5, oy + Self.Position.Y + 0.5);
        }
    }

    /// <summary>A place in island metres as a tile of the window, pulled inside the window if it's off it.</summary>
    public TilePos ClampedLocal(double x, double y)
    {
        var (ox, oy) = Sim.IslandOrigin;
        int lx = (int)Math.Floor(x - ox), ly = (int)Math.Floor(y - oy);
        return new TilePos(Math.Clamp(lx, 2, Math.Max(2, Sim.Map.Width - 3)), Math.Clamp(ly, 2, Math.Max(2, Sim.Map.Height - 3)));
    }

    public int Stage(NeedKind kind) => Sim.NeedStage(Self, kind);

    public bool Daylight => Sim.AmbientLightPercent >= Simulation.DaylightPercent;

    /// <summary>Game hours since the run began.</summary>
    public double HoursOnIsland => Now / (double)WorldClock.TicksPerGameHour;

    /// <summary>The survivor's own island map, or null if map knowledge is off.</summary>
    public MapKnowledge? Knowledge => Sim.Knowledge(Self);

    /// <summary>The island, when the run is on one.</summary>
    public IslandWorld? World => Sim.Session.Island?.World;

    /// <summary>The first carried item (not empty) that fits.</summary>
    public Item? Find(Func<Item, bool> wanted) => Self.Inventory.All.FirstOrDefault(i => i.Amount > 0 && wanted(i));
}

/// <summary>
/// One line of the decision trace: when, the goal chosen and its plan, every drive's best score at that moment, the needs
/// it couldn't act on, why the last plan ended, and where the survivor stood (island metres).
/// </summary>
public sealed record DecisionRecord(long Tick, string Clock, string Goal, Drive Drive, double Score, string Why, IReadOnlyList<string> Plan,
    string? LastEnded, IReadOnlyDictionary<Drive, double> Drives, IReadOnlyList<string> Unmet, double X, double Y)
{
    /// <summary>The record as one line of JSON.</summary>
    public string ToJsonLine()
    {
        var drives = new JsonObject();
        foreach (var (drive, score) in Drives.OrderBy(d => d.Key))
            drives[drive.ToString().ToLowerInvariant()] = Math.Round(score, 3);
        var o = new JsonObject
        {
            ["tick"] = Tick,
            ["clock"] = Clock,
            ["goal"] = Goal,
            ["drive"] = Drive.ToString().ToLowerInvariant(),
            ["score"] = Math.Round(Score, 3),
            ["why"] = Why,
            ["plan"] = new JsonArray(Plan.Select(p => (JsonNode?)JsonValue.Create(p)).ToArray()),
            ["lastEnded"] = LastEnded,
            ["drives"] = drives,
            ["unmet"] = new JsonArray(Unmet.Select(u => (JsonNode?)JsonValue.Create(u)).ToArray()),
            ["x"] = Math.Round(X, 1),
            ["y"] = Math.Round(Y, 1),
        };
        return o.ToJsonString();
    }
}

/// <summary>
/// The demo mode's survivor (D1): an <see cref="IActorController"/> that plays through the same actions as the player and
/// knows only what its survivor could know (its senses, its own island map, its kit), unless the demo was set up
/// all-seeing. Each turn it scores its goals (utility over drives: survival, exploration, missions, extraction, weighted
/// by its personality), keeps to its current plan unless something scores clearly higher, and turns the winning goal
/// into a short plan of actions. A need in the red wins whatever the weights (<see cref="RedUrgency"/>). Every choice
/// goes to the decision trace with the drives' scores and why the last plan ended.
/// <para>
/// D1 was the core (tend wounds, sleep, explore its own map, take a known way off). D2 added survival: it remembers the
/// water, sources and fire pits it has seen (<see cref="BotMemory"/>), walks back to water to drink, fill and treat, gathers
/// food it can harvest, fetches firewood in the evening, makes a fire at nightfall, boils and cooks at it with a pot, and
/// hides in thick cover or runs from a threat. Looting, crafting and repairs come with D3; leads and missions with D4. It
/// isn't saved: a demo save hands the survivor to a player.
/// </para>
/// </summary>
public sealed class SurvivorBot : IActorController, IWindowShiftListener
{
    /// <summary>A survival goal this urgent wins whatever the personality weighs.</summary>
    public const double RedUrgency = 0.8;

    /// <summary>How much better another goal must score to interrupt the current plan.</summary>
    public const double Hysteresis = 0.15;

    /// <summary>Sleep goes half a minute at a time, so noises still wake it.</summary>
    public const int SleepTurnTicks = Simulation.NoiseMemoryTicks;

    /// <summary>A threat this many tiles away, or more, doesn't worry it.</summary>
    public const int FearRange = 40;

    private readonly Goal[] _goals;
    private readonly ContactMemory _memory = new(AiProfile.Human);
    private readonly HashSet<int> _unreachableCells = new(), _unreachableSites = new();
    private readonly SortedSet<string> _routes = new(StringComparer.Ordinal);
    private readonly long[] _driveTicks = new long[4];
    private readonly Dictionary<string, int> _endings = new(StringComparer.Ordinal);
    private readonly Action<DecisionRecord>? _trace;
    private Plan? _plan;
    private double _planScore;
    private string? _lastEnded;
    private long _lastThinkTick = long.MinValue;
    private long _accountedTick;
    private (long Tick, string Why)? _refusal;
    private IDisposable? _listening;
    private Actor? _self;

    /// <param name="profile">The personality, already jittered for the run.</param>
    /// <param name="home">Where it landed, island metres: a cautious bot explores around it.</param>
    /// <param name="allSeeing">Read the world directly (threats where they are, sites it hasn't found): the demo's toggle.</param>
    /// <param name="trace">Where each decision goes (the run's decisions.jsonl), or null.</param>
    public SurvivorBot(PersonalityProfile profile, (double X, double Y) home, bool allSeeing = false, Action<DecisionRecord>? trace = null)
    {
        Profile = profile ?? throw new ArgumentNullException(nameof(profile));
        Home = home;
        AllSeeing = allSeeing;
        _trace = trace;
        _goals =
        [
            new TendGoal(), new FleeGoal(), new DrinkGoal(), new EatGoal(), new CampGoal(), new CookGoal(), new SleepGoal(),
            new RefillGoal(), new FuelGoal(), new ForageGoal(),
            new ExploreGoal(), new MissionGoal(), new ExtractGoal(), new RestGoal(),
        ];
    }

    public PersonalityProfile Profile { get; }

    /// <summary>The places it has seen: water, sources, fire pits (D2).</summary>
    internal BotMemory Memory { get; } = new();

    /// <summary>Spots of fresh water it remembers.</summary>
    public int KnownWater => Memory.WaterCount;

    /// <summary>Resource sources it remembers.</summary>
    public int KnownSources => Memory.SourceCount;

    /// <summary>Fire pits it remembers (its own included).</summary>
    public int KnownPits => Memory.Pits.Count;

    public (double X, double Y) Home { get; }

    public bool AllSeeing { get; }

    /// <summary>The ways off the island it knows and can use (until P7, the debug extraction once the radio is repaired).</summary>
    public IReadOnlyCollection<string> KnownRoutes => _routes;

    /// <summary>The route it has asked to leave by: the run calls <see cref="Simulation.Extract"/> for it.</summary>
    public string? RequestedRoute { get; private set; }

    /// <summary>The goal of the plan it's on, or null.</summary>
    public string? CurrentGoal => _plan?.Goal.Name;

    /// <summary>Game ticks spent on each drive's plans, by <see cref="Drive"/> (time with no plan counts as survival).</summary>
    public IReadOnlyList<long> DriveTicks => _driveTicks;

    /// <summary>Plans chosen.</summary>
    public int Decisions { get; private set; }

    /// <summary>Plans dropped for a goal that scored clearly higher.</summary>
    public int Interruptions { get; private set; }

    /// <summary>Plans that failed (no path, a refusal, the item gone).</summary>
    public int PlansFailed { get; private set; }

    /// <summary>How plans ended other than done, with counts: "explore: failed: found no way there", "sleep: interrupted by drink".</summary>
    public IReadOnlyDictionary<string, int> Endings => _endings;

    /// <summary>Learns a way off the island it can use (the run tells it when the radio is repaired).</summary>
    public void LearnRoute(string route)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(route);
        _routes.Add(route);
    }

    internal void RequestExtraction(string route) => RequestedRoute = route;

    /// <summary>The sim's reason if it refused one of the survivor's actions at or after a tick, else null.</summary>
    internal string? RefusedSince(long tick) => _refusal is { } r && r.Tick >= tick ? r.Why : null;

    internal void MarkUnreachable(int target, bool site) => (site ? _unreachableSites : _unreachableCells).Add(target);

    internal bool IsUnreachable(int target, bool site) => (site ? _unreachableSites : _unreachableCells).Contains(target);

    internal int UnreachableCount => _unreachableCells.Count + _unreachableSites.Count;

    /// <summary>The streamed map scrolled: what it remembers moves with it (its plans are in island metres).</summary>
    public void OnWindowShifted(int dx, int dy, WorldMap map) => _memory.Shift(dx, dy, map);

    public ActorAction? Decide(Actor self, Simulation sim)
    {
        long now = sim.CurrentTick;
        _self ??= self;
        _listening ??= sim.Session.Observe(ObserverStage.Presentation, Notice);
        Account(now);

        long since = _lastThinkTick == long.MinValue ? now - Simulation.NoiseMemoryTicks : _lastThinkTick;
        _lastThinkTick = now;
        BotThreat? threat;
        if (AllSeeing)
            threat = TrueThreat(self, sim);
        else
        {
            _memory.Observe(sim, self, PerceptionSystem.Perceive(sim, self, since));
            _memory.Forget(now);
            threat = RememberedThreat(self, now);
        }
        Memory.Survey(sim, self, AllSeeing);
        var view = new BotView(this, self, sim, threat);

        // a reflex, not a plan: nobody stands in a fire, or by one that isn't in a pit (a pit fire spreads to nothing)
        if (InDangerFromFire(self, sim) && sim.FleeFire(self, Simulation.FireFearHuman) is { } away)
            return away;

        var options = new (Goal Goal, GoalOption Option, double Score)[_goals.Length];
        for (int i = 0; i < _goals.Length; i++)
        {
            GoalOption option = _goals[i].Consider(view);
            options[i] = (_goals[i], option, Score(_goals[i], option));
        }
        var ranked = options.Select((o, i) => (o.Goal, o.Option, o.Score, Order: i))
            .Where(o => o.Score > 0).OrderByDescending(o => o.Score).ThenBy(o => o.Order).ToList();

        if (_plan is { } current && ranked.Count > 0)
        {
            double fresh = options.First(o => o.Goal == current.Goal).Score;
            double held = Math.Max(fresh, _planScore);
            var best = ranked[0];
            bool redOverride = best.Goal.Drive == Drive.Survival && best.Option.Urgency >= RedUrgency && held < 1;
            if (best.Goal != current.Goal && (best.Score > held + Hysteresis || redOverride))
            {
                End($"interrupted by {best.Goal.Name}");
                Interruptions++;
            }
        }

        var tried = new HashSet<Goal>();
        for (int attempt = 0; attempt < 4; attempt++)
        {
            if (_plan is null && !Choose(view, options, ranked, tried))
                break;
            Plan plan = _plan!;
            StepOutcome outcome = plan.Advance(view);
            if (outcome.State == StepState.Running && outcome.Action is { } action)
                return action;
            if (outcome.State == StepState.Failed)
            {
                PlansFailed++;
                End($"failed: {outcome.Why}");
                plan.OnFail?.Invoke(outcome.Why ?? "");
            }
            else
                End("done");
        }
        return new WaitAction(self.Movement.StepTicks);
    }

    /// <summary>
    /// The run is over (death, extraction, the day limit): the time since the last turn goes to the current drive, and the
    /// trace gets a last line for the plan it was on.
    /// </summary>
    public void Close(Simulation sim, long now, string why)
    {
        ArgumentNullException.ThrowIfNull(sim);
        Account(now);
        End(why, counted: false);
        if (_trace is not null && _self is not null)
        {
            var (ox, oy) = sim.IslandOrigin;
            _trace(new DecisionRecord(now, ClockText(sim, now), "end", Drive.Survival, 0, why, Array.Empty<string>(), _lastEnded,
                new Dictionary<Drive, double>(), Array.Empty<string>(), ox + _self.Position.X + 0.5, oy + _self.Position.Y + 0.5));
            _lastEnded = null;
        }
        _listening?.Dispose();
        _listening = null;
    }

    /// <summary>On a burning tile, or within reach of a fire that isn't a pit's.</summary>
    private static bool InDangerFromFire(Actor self, Simulation sim)
    {
        TilePos at = self.Position;
        for (int dy = -Simulation.FireFearHuman; dy <= Simulation.FireFearHuman; dy++)
        {
            for (int dx = -Simulation.FireFearHuman; dx <= Simulation.FireFearHuman; dx++)
            {
                var t = new TilePos(at.X + dx, at.Y + dy);
                if (sim.FireAt(t) is not null && (t == at || sim.PitAt(t) is null))
                    return true;
            }
        }
        return false;
    }

    private double Score(Goal goal, GoalOption option)
    {
        if (!option.CanAct)
            return 0;
        if (goal.Drive == Drive.Survival && option.Urgency >= RedUrgency)
            return 1 + option.Urgency;
        return option.Urgency * Profile.Weight(goal.Drive);
    }

    private bool Choose(BotView view, (Goal Goal, GoalOption Option, double Score)[] options,
        List<(Goal Goal, GoalOption Option, double Score, int Order)> ranked, HashSet<Goal> tried)
    {
        foreach (var candidate in ranked)
        {
            if (!tried.Add(candidate.Goal) || candidate.Option.Make is not { } make)
                continue;
            if (make(view) is not { } plan)
                continue;
            _plan = plan;
            _planScore = candidate.Score;
            Decisions++;
            Write(view, candidate.Goal, candidate.Option, candidate.Score, plan, options);
            return true;
        }
        return false;
    }

    /// <param name="counted">Whether it counts among the ways plans end early (the run ending doesn't).</param>
    private void End(string why, bool counted = true)
    {
        if (_plan is null)
            return;
        string goal = _plan.Goal.Name;
        _lastEnded = $"{goal}: {why}";
        if (counted && why != "done")
        {
            string key = why.StartsWith("interrupted", StringComparison.Ordinal) ? $"{goal}: interrupted" : _lastEnded;
            _endings[key] = _endings.GetValueOrDefault(key) + 1;
        }
        _plan = null;
        _planScore = 0;
    }

    private void Write(BotView view, Goal goal, GoalOption option, double score, Plan plan,
        (Goal Goal, GoalOption Option, double Score)[] options)
    {
        if (_trace is null)
            return;
        var drives = new Dictionary<Drive, double>();
        foreach (Drive drive in Enum.GetValues<Drive>())
            drives[drive] = options.Where(o => o.Goal.Drive == drive).Select(o => o.Score).DefaultIfEmpty(0).Max();
        var unmet = options.Where(o => o.Option.Urgency > 0 && o.Option.Make is null && o.Option.Why.Length > 0)
            .Select(o => o.Option.Why).ToList();
        var (x, y) = view.Island;
        _trace(new DecisionRecord(view.Now, ClockText(view.Sim, view.Now), goal.Name, goal.Drive, score, option.Why, plan.Describe(),
            _lastEnded, drives, unmet, x, y));
        _lastEnded = null;
    }

    /// <summary>"day 2 06:40", or game seconds without a clock.</summary>
    public static string ClockText(Simulation sim, long tick) =>
        sim.Clock is { } clock
            ? string.Create(CultureInfo.InvariantCulture, $"day {clock.Day(tick)} {clock.Hour(tick):00}:{clock.Minute(tick):00}")
            : Ticks.Format(tick);

    private void Account(long now)
    {
        Drive drive = _plan?.Goal.Drive ?? Drive.Survival;
        if (now > _accountedTick)
            _driveTicks[(int)drive] += now - _accountedTick;
        _accountedTick = Math.Max(_accountedTick, now);
    }

    private void Notice(SimEvent e)
    {
        if (e.Payload is MoveBlockedPayload blocked && _self is not null && ReferenceEquals(blocked.Actor, _self))
            _refusal = (e.Tick, blocked.Reason);
    }

    /// <summary>The most worrying threat it remembers: confidence times nearness.</summary>
    private BotThreat? RememberedThreat(Actor self, long now)
    {
        BotThreat? worst = null;
        foreach (Contact contact in _memory.All)
        {
            if (contact.Class != ContactClass.Threat)
                continue;
            int distance = FleeStep.Chebyshev(self.Position, contact.Estimate);
            int nearness = Math.Max(0, 100 - distance * 100 / FearRange);
            int worry = contact.Confidence(now, _memory.Profile) * nearness / 100;
            if (worry > 0 && (worst is null || worry > worst.Value.Worry))
                worst = new BotThreat(contact.Estimate, worry, contact.Cue.Length > 0 ? contact.Cue : "something dangerous");
        }
        return worst;
    }

    /// <summary>All-seeing: the nearest animal that isn't a person, wherever it is, by nearness alone.</summary>
    private static BotThreat? TrueThreat(Actor self, Simulation sim)
    {
        BotThreat? worst = null;
        foreach (Actor other in sim.Actors)
        {
            if (ReferenceEquals(other, self) || other.IsGone || other.Species.Name == Species.Human.Name)
                continue;
            int distance = FleeStep.Chebyshev(self.Position, other.Position);
            int worry = Math.Max(0, 100 - distance * 100 / FearRange);
            if (worry > 0 && (worst is null || worry > worst.Value.Worry))
                worst = new BotThreat(other.Position, worry, other.Species.Name);
        }
        return worst;
    }
}

/// <summary>
/// The do-nothing bot (D0): waits a game minute every turn, so a run measures how fast the world itself runs headless
/// (weather, tides, power, sources) and proves the demo's files without any decisions.
/// </summary>
public sealed class WaitingBot : IActorController
{
    public ActorAction? Decide(Actor self, Simulation sim) => new WaitAction(WorldClock.TicksPerGameMinute);
}
