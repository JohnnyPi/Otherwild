using Otherwild.Sim.Actors;
using Otherwild.Sim.Navigation;
using Otherwild.Sim.World;

namespace Otherwild.Sim.DemoMode;

/// <summary>Where a plan step has got to.</summary>
internal enum StepState : byte
{
    Running,
    Done,
    Failed,
}

/// <summary>What a step says this turn: an action to take, or that it's done, or that it failed and why.</summary>
internal readonly record struct StepOutcome(StepState State, ActorAction? Action, string? Why)
{
    public static StepOutcome Run(ActorAction action) => new(StepState.Running, action, null);

    public static readonly StepOutcome Done = new(StepState.Done, null, null);

    public static StepOutcome Fail(string why) => new(StepState.Failed, null, why);
}

/// <summary>One step of a plan: built from the same actions a player has.</summary>
internal abstract class PlanStep
{
    /// <summary>"drink from the water bottle", "walk to the unseen ground 420 m north-east".</summary>
    public abstract string Describe { get; }

    /// <summary>The next action, or done, or failed. Called once per turn while the step is current.</summary>
    public abstract StepOutcome Advance(BotView view);
}

/// <summary>
/// A short sequence of steps for one goal (go to the stream; fill the canteen; drink). Steps run in order; the plan is
/// done when the last is, and fails when any step fails.
/// </summary>
internal sealed class Plan
{
    private readonly List<PlanStep> _steps;
    private int _next;

    public Plan(Goal goal, IEnumerable<PlanStep> steps, Action<string>? onFail = null)
    {
        Goal = goal;
        _steps = steps.ToList();
        OnFail = onFail;
    }

    public Goal Goal { get; }

    /// <summary>Called with the reason when a step fails (an exploration target marked unreachable, say).</summary>
    public Action<string>? OnFail { get; }

    /// <summary>The steps as words, for the decision trace.</summary>
    public IReadOnlyList<string> Describe() => _steps.Select(s => s.Describe).ToList();

    /// <summary>The next action, or done (no more steps), or failed.</summary>
    public StepOutcome Advance(BotView view)
    {
        while (_next < _steps.Count)
        {
            StepOutcome outcome = _steps[_next].Advance(view);
            switch (outcome.State)
            {
                case StepState.Running:
                    return outcome;
                case StepState.Failed:
                    return outcome;
                default:
                    _next++;
                    break;
            }
        }
        return StepOutcome.Done;
    }
}

/// <summary>
/// One action, then done: unless the sim refused it (the bot heard the refusal), when the step fails with the sim's
/// reason.
/// </summary>
internal sealed class ActStep : PlanStep
{
    private readonly Func<BotView, ActorAction?> _action;
    private readonly string _describe;
    private long? _issuedTick;

    /// <param name="action">The action now, or null if it can no longer be done (the step then fails).</param>
    public ActStep(string describe, Func<BotView, ActorAction?> action)
    {
        _describe = describe;
        _action = action;
    }

    public override string Describe => _describe;

    public override StepOutcome Advance(BotView view)
    {
        if (_issuedTick is { } issued)
            return view.Bot.RefusedSince(issued) is { } why ? StepOutcome.Fail(why) : StepOutcome.Done;
        if (_action(view) is not { } action)
            return StepOutcome.Fail($"can't {_describe} any more");
        _issuedTick = view.Now;
        return StepOutcome.Run(action);
    }
}

/// <summary>
/// The same action again and again until a condition holds (drink until no longer thirsty), at most a number of times;
/// fails when the sim refuses or the action can't be made, unless the condition already holds.
/// </summary>
internal sealed class RepeatStep : PlanStep
{
    private readonly Func<BotView, ActorAction?> _action;
    private readonly Func<BotView, bool> _enough;
    private readonly string _describe;
    private readonly int _most;
    private int _done;
    private long? _issuedTick;

    public RepeatStep(string describe, Func<BotView, ActorAction?> action, Func<BotView, bool> enough, int most)
    {
        _describe = describe;
        _action = action;
        _enough = enough;
        _most = most;
    }

    public override string Describe => _describe;

    public override StepOutcome Advance(BotView view)
    {
        if (_issuedTick is { } issued && view.Bot.RefusedSince(issued) is { } why)
            return _done > 1 ? StepOutcome.Done : StepOutcome.Fail(why);
        if (_enough(view) || _done >= _most)
            return StepOutcome.Done;
        if (_action(view) is not { } action)
            return _done > 0 ? StepOutcome.Done : StepOutcome.Fail($"can't {_describe} any more");
        _done++;
        _issuedTick = view.Now;
        return StepOutcome.Run(action);
    }
}

/// <summary>Sleeps half a minute at a time until rested or woken. Fails at once if sleep isn't possible now.</summary>
internal sealed class SleepStep : PlanStep
{
    private bool _lay;

    public override string Describe => "sleep until rested";

    public override StepOutcome Advance(BotView view)
    {
        if (view.Self.Needs is not { } needs)
            return StepOutcome.Fail("has no needs to sleep off");
        if (_lay && !needs.Asleep)
            return StepOutcome.Done; // woken (a noise, a wound, the cold) or got up rested
        if (_lay && needs.Fatigue <= 0)
            return StepOutcome.Done;
        if (!_lay && view.Sim.SleepBlock(view.Self) is { } why)
            return StepOutcome.Fail(why);
        _lay = true;
        return StepOutcome.Run(new SleepAction(SurvivorBot.SleepTurnTicks));
    }
}

/// <summary>
/// Walks towards a place in island metres, through the streamed window (a place off the window is walked towards its
/// edge, and the window follows), until <c>arrived</c> holds. Fails when there's no path for a while, or no progress
/// over <see cref="StallTurns"/> turns.
/// </summary>
internal sealed class WalkStep : PlanStep
{
    /// <summary>Turns without getting half a metre closer before giving up.</summary>
    public const int StallTurns = 240;

    /// <summary>Turns of the path-finder finding no way before giving up.</summary>
    public const int MostBlockedTurns = 25;

    private readonly double _x, _y;
    private readonly Func<BotView, bool> _arrived;
    private readonly string _describe;
    private readonly int _tolerance;
    private GoToController? _goTo;
    private TilePos _goal;
    private double _best = double.MaxValue;
    private int _sinceBetter;
    private int _blocked;

    /// <param name="tolerance">How near the path-finder takes it, in tiles: 1 when beside the place will do (water, a
    /// source, a pit), 0 when it must stand on it (a hiding place).</param>
    public WalkStep(double x, double y, string describe, Func<BotView, bool> arrived, int tolerance = 1)
    {
        _x = x;
        _y = y;
        _describe = describe;
        _arrived = arrived;
        _tolerance = Math.Max(0, tolerance);
    }

    public override string Describe => _describe;

    public override StepOutcome Advance(BotView view)
    {
        if (_arrived(view))
            return StepOutcome.Done;
        var (hx, hy) = view.Island;
        double distance = Math.Sqrt((hx - _x) * (hx - _x) + (hy - _y) * (hy - _y));
        if (distance < _best - 0.5)
        {
            _best = distance;
            _sinceBetter = 0;
        }
        else if (++_sinceBetter > StallTurns)
            return StepOutcome.Fail("made no progress");
        _goal = view.ClampedLocal(_x, _y);
        _goTo ??= new GoToController(() => _goal, _tolerance);
        ActorAction action = _goTo.Decide(view.Self, view.Sim) ?? new WaitAction(view.Self.Movement.StepTicks);
        if (action is WaitAction)
        {
            if (++_blocked > MostBlockedTurns)
                return StepOutcome.Fail("found no way there");
        }
        else
            _blocked = 0;
        return StepOutcome.Run(action);
    }
}

/// <summary>Runs from a danger, the step that most widens the gap each turn (sprinting while there's breath), until it's out of mind.</summary>
internal sealed class FleeStep : PlanStep
{
    /// <summary>Safe once the danger is this far, in tiles, or no longer in mind.</summary>
    public const int SafeTiles = 45;

    public override string Describe => "get away from the danger";

    public override StepOutcome Advance(BotView view)
    {
        if (view.Threat is not { } threat || Chebyshev(view.Self.Position, threat.At) >= SafeTiles)
            return StepOutcome.Done;
        Direction? best = null;
        int bestScore = Chebyshev(view.Self.Position, threat.At) * 10 - 1;
        foreach (Direction direction in Directions.All)
        {
            if (!view.Sim.CanMove(view.Self, direction))
                continue;
            TilePos to = view.Self.Position.Offset(direction);
            int score = Chebyshev(to, threat.At) * 10;
            if (score > bestScore)
            {
                best = direction;
                bestScore = score;
            }
        }
        if (best is not { } step)
            return StepOutcome.Fail("cornered");
        bool sprint = view.Sim.HasBreathToSprint(view.Self) && view.Self.Health.CanSprint;
        return StepOutcome.Run(new MoveAction(step, Sprint: sprint));
    }

    internal static int Chebyshev(TilePos a, TilePos b) => Math.Max(Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));
}

/// <summary>Asks the run to take a known way off the island (until P7's routes, the debug extraction), then waits a moment.</summary>
internal sealed class ExtractStep : PlanStep
{
    private readonly string _route;

    public ExtractStep(string route) => _route = route;

    public override string Describe => $"leave by the {_route}";

    public override StepOutcome Advance(BotView view)
    {
        view.Bot.RequestExtraction(_route);
        return StepOutcome.Run(new WaitAction(view.Self.Movement.StepTicks));
    }
}

/// <summary>
/// Gathers once from a source within reach (D2), by its handle; fails with the sim's own reason if it can't (no tool,
/// picked clean, out of reach). When it turns out picked clean, the bot remembers that for a while.
/// </summary>
internal sealed class GatherStep : PlanStep
{
    /// <summary>A source found picked clean is left alone this long (a game day).</summary>
    public const long EmptyForTicks = WorldClock.TicksPerGameDay;

    private readonly int _index;
    private readonly string _name;
    private long? _issuedTick;

    public GatherStep(int index, string name)
    {
        _index = index;
        _name = name;
    }

    public override string Describe => $"gather from the {_name}";

    public override StepOutcome Advance(BotView view)
    {
        if (_issuedTick is { } issued)
            return view.Bot.RefusedSince(issued) is { } refused ? Failed(view, refused) : StepOutcome.Done;
        if (view.Sim.Sources?.At(_index) is not { } source)
            return StepOutcome.Fail($"the {_name} is gone");
        if (view.Sim.GatherRefusal(view.Self, source) is { } why)
            return Failed(view, why);
        _issuedTick = view.Now;
        return StepOutcome.Run(new GatherAction(_index));
    }

    private StepOutcome Failed(BotView view, string why)
    {
        if ((why.Contains("picked clean", StringComparison.Ordinal) || why.Contains("nothing left", StringComparison.Ordinal))
            && view.Bot.Memory.Source(_index) is { } known)
            known.EmptyUntil = view.Now + EmptyForTicks;
        return StepOutcome.Fail(why);
    }
}

/// <summary>Waits a game minute at a time until something holds, failing if it takes longer than allowed or a condition says to give up.</summary>
internal sealed class WaitUntilStep : PlanStep
{
    private readonly Func<BotView, bool> _until;
    private readonly Func<BotView, string?>? _giveUp;
    private readonly long _mostTicks;
    private readonly string _describe;
    private long? _since;

    public WaitUntilStep(string describe, Func<BotView, bool> until, long mostTicks, Func<BotView, string?>? giveUp = null)
    {
        _describe = describe;
        _until = until;
        _mostTicks = mostTicks;
        _giveUp = giveUp;
    }

    public override string Describe => _describe;

    public override StepOutcome Advance(BotView view)
    {
        _since ??= view.Now;
        if (_until(view))
            return StepOutcome.Done;
        if (_giveUp?.Invoke(view) is { } why)
            return StepOutcome.Fail(why);
        if (view.Now - _since.Value > _mostTicks)
            return StepOutcome.Fail("waited too long");
        return StepOutcome.Run(new WaitAction(WorldClock.TicksPerGameMinute));
    }
}

/// <summary>Moves off a tile onto any free one beside it (off a fire pit before lighting it, say); done at once if it needn't.</summary>
internal sealed class StepOffStep : PlanStep
{
    private readonly Func<BotView, bool> _needed;
    private readonly string _describe;
    private bool _moved;

    public StepOffStep(string describe, Func<BotView, bool> needed)
    {
        _describe = describe;
        _needed = needed;
    }

    public override string Describe => _describe;

    public override StepOutcome Advance(BotView view)
    {
        if (_moved || !_needed(view))
            return StepOutcome.Done;
        foreach (Direction d in Directions.All)
        {
            if (view.Sim.CanMove(view.Self, d))
            {
                _moved = true;
                return StepOutcome.Run(new MoveAction(d));
            }
        }
        return StepOutcome.Fail("nowhere to step aside to");
    }
}

/// <summary>
/// Lays a fire in the pit within reach (D2b): tinder first (carried, else made by hand from a husk, stick or branch, else
/// gathered), then wood, until the pit holds <see cref="BotKit.CampFuelSteps"/>. With a source in reach (a staged camp),
/// the wood comes from the source a gather at a time, and the wood it came carrying is kept back until the source is
/// picked clean; anything a gather left at its feet (the pack was full) is picked up and laid. Done once the pit is laid,
/// or once there's nothing more to lay and the pit has tinder and at least <see cref="BotKit.LightFuelSteps"/>; fails
/// short of that.
/// </summary>
internal sealed class FuelPitStep : PlanStep
{
    /// <summary>Actions it takes at most before settling for what's laid.</summary>
    public const int MostActions = 40;

    private readonly string _describe;
    private readonly int? _source;
    private int? _keepSteps;
    private bool _sourceDone;
    private long? _issuedTick;
    private bool _issuedGather;
    private int _actions;

    /// <param name="source">The handle of the source to gather wood from, or null to lay only what it carries.</param>
    public FuelPitStep(string describe, int? source)
    {
        _describe = describe;
        _source = source;
    }

    public override string Describe => _describe;

    public override StepOutcome Advance(BotView view)
    {
        if (BotKit.PitWithinReach(view) is not { } pit || view.Sim.TileOf(pit) is not { } tile)
            return StepOutcome.Fail("no fire pit within reach");
        if (_issuedTick is { } issued && view.Bot.RefusedSince(issued) is { } why)
        {
            if (!_issuedGather)
                return Ready(view, pit) ? StepOutcome.Done : StepOutcome.Fail(why);
            SourceSpent(view, why);
        }
        _issuedTick = null;
        _issuedGather = false;
        view.Bot.Memory.RememberPit(pit.X, pit.Y);
        if (pit.Tinder && view.Sim.FuelIn(pit) >= BotKit.CampFuelSteps)
            return StepOutcome.Done;
        if (_actions >= MostActions)
            return Ready(view, pit) ? StepOutcome.Done : StepOutcome.Fail("couldn't lay enough to light");
        _keepSteps ??= _source is null ? 0 : BotKit.WoodSteps(view);
        Direction? way = tile == view.Self.Position ? null : BotKit.WayTo(view, tile);
        if (tile != view.Self.Position && way is null)
            return StepOutcome.Fail("the pit is out of reach");
        if (Next(view, pit, way) is not { } action)
            return Ready(view, pit) ? StepOutcome.Done : StepOutcome.Fail(pit.Tinder ? "too little wood to light" : "no tinder");
        _actions++;
        _issuedTick = view.Now;
        _issuedGather = action is GatherAction;
        return StepOutcome.Run(action);
    }

    /// <summary>Tinder and enough besides to be worth lighting.</summary>
    private static bool Ready(BotView view, FirePit pit) => pit.Tinder && view.Sim.FuelIn(pit) >= BotKit.LightFuelSteps;

    private ActorAction? Next(BotView v, FirePit pit, Direction? way)
    {
        // fuel a gather left at its feet: pick it up first
        foreach (WorldItem lying in v.Sim.ItemsAt(v.Self.Position))
        {
            if (PitRules.FuelOf(lying.Item.Kind) is not null && v.Self.Inventory.PlaceFor(lying.Item).Ok)
                return new PickUpAction(lying.Item.Id);
        }
        if (!pit.Tinder)
        {
            if (BotKit.Tinder(v) is { } tinder)
                return new FeedPitAction(tinder.Id, way);
            if (BotKit.TinderRecipe(v) is { } recipe)
                return new ProcessAction(recipe.Id);
            return Gather(v);
        }
        int wood = BotKit.WoodSteps(v);
        if (wood > (_keepSteps ?? 0) || SourceLeft(v) is null)
            return BotKit.Wood(v) is { } piece ? new FeedPitAction(Spare(v, wood) ?? piece.Id, way) : null;
        return Gather(v);
    }

    /// <summary>A carried piece of wood no bigger than what's spare above the wood kept back, or null.</summary>
    private int? Spare(BotView v, int wood)
    {
        int spare = wood - (_keepSteps ?? 0);
        return v.Find(i => PitRules.FuelOf(i.Kind) is { Tinder: false } fuel && fuel.Steps <= spare)?.Id;
    }

    /// <summary>The source, if it can still be gathered from now.</summary>
    private SourceInstance? SourceLeft(BotView v)
    {
        if (_sourceDone || _source is not { } index || v.Sim.Sources?.At(index) is not { } source)
            return null;
        if (v.Sim.GatherRefusal(v.Self, source) is { } why)
        {
            SourceSpent(v, why);
            return null;
        }
        return source;
    }

    private ActorAction? Gather(BotView v) => SourceLeft(v) is { } source ? new GatherAction(source.Index) : null;

    /// <summary>The source can't be gathered from any more; if it's picked clean, the bot remembers that for a while.</summary>
    private void SourceSpent(BotView v, string why)
    {
        _sourceDone = true;
        if ((why.Contains("picked clean", StringComparison.Ordinal) || why.Contains("nothing left", StringComparison.Ordinal))
            && _source is { } index && v.Bot.Memory.Source(index) is { } known)
            known.EmptyUntil = v.Now + GatherStep.EmptyForTicks;
    }
}
