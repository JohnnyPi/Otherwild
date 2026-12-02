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
    private GoToController? _goTo;
    private TilePos _goal;
    private double _best = double.MaxValue;
    private int _sinceBetter;
    private int _blocked;

    public WalkStep(double x, double y, string describe, Func<BotView, bool> arrived)
    {
        _x = x;
        _y = y;
        _describe = describe;
        _arrived = arrived;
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
        _goTo ??= new GoToController(() => _goal, 1);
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
