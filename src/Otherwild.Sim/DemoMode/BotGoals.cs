using Otherwild.Sim.Actors;
using Otherwild.Sim.ContentIntegration;
using Otherwild.Sim.World;
using Otherwild.Sim.World.Generation;

namespace Otherwild.Sim.DemoMode;

/// <summary>
/// What a goal makes of the moment: how urgent it is (0 to 1), in a few words why, and how to make the plan, or null
/// when it matters but can't be acted on now (thirsty with nothing to drink): an unmet need, noted in the trace.
/// </summary>
internal readonly record struct GoalOption(double Urgency, string Why, Func<BotView, Plan?>? Make)
{
    public static readonly GoalOption None = new(0, "", null);

    public bool CanAct => Make is not null && Urgency > 0;
}

/// <summary>Something the bot may want: a drive, and what it makes of the moment.</summary>
internal abstract class Goal
{
    protected Goal(string name, Drive drive)
    {
        Name = name;
        Drive = drive;
    }

    /// <summary>"drink", "explore": the trace's name for it.</summary>
    public string Name { get; }

    public Drive Drive { get; }

    public abstract GoalOption Consider(BotView view);

    /// <summary>How urgent a need is at each stage: index by stage, the last entry for the worst.</summary>
    protected static double ByStage(int stage, params double[] urgencies) =>
        urgencies[Math.Clamp(stage, 0, urgencies.Length - 1)];

    protected Plan Steps(params PlanStep[] steps) => new(this, steps);
}

/// <summary>A bleed first, then bad pain, a dirty wound, an infection, untreated water: from the survivor's own kit.</summary>
internal sealed class TendGoal : Goal
{
    public TendGoal() : base("tend wounds", Drive.Survival)
    {
    }

    public override GoalOption Consider(BotView v)
    {
        long now = v.Now;
        Actor self = v.Self;
        double tolerance = v.Bot.Profile.WoundTolerance;
        if (self.Health.BleedingWounds > 0)
        {
            if (v.Find(i => i.Def.Has(ItemHandlers.StopBleeding)) is { } bandage)
                return Use(1.0, "bleeding", bandage, "stop the bleeding with");
            if (self.Health.CanTreat && self.Inventory.HasWith(ItemHandlers.FirstAid))
                return new GoalOption(1.0, "bleeding", _ => Steps(new ActStep("patch up the wound", view => new TreatAction())));
            return new GoalOption(1.0, "bleeding, nothing to stop it", null);
        }
        if (self.Needs is not { } needs)
            return GoalOption.None;
        int pain = v.Stage(NeedKind.Pain);
        if (pain >= 2 && !needs.OnPainkillers(now) && v.Find(i => i.Def.Has(ItemHandlers.Painkillers)) is { } pills)
            return Use(pain >= 3 ? 0.85 : 0.5 * (1 - tolerance), $"pain {pain}", pills, "take");
        if (v.Sim.UncleanedWounds(self) > 0 && v.Find(i => i.Def.Has(ItemHandlers.CleanWounds)) is { } clean)
            return Use(0.6 * (1 - tolerance), "a wound to clean", clean, "clean the wound with");
        int sickness = v.Stage(NeedKind.Sickness);
        if (sickness >= 2 && !needs.OnAntibiotics(now) && v.Find(i => i.Def.Has(ItemHandlers.Antibiotics)) is { } cure)
            return Use(sickness >= 3 ? 0.9 : 0.6, $"sickness {sickness}", cure, "take");
        if (v.Find(i => i.Unsafe) is not null && v.Find(i => i.Def.Has(ItemHandlers.TreatWater)) is { } tablet)
            return Use(0.3, "untreated water carried", tablet, "treat the water with");
        return GoalOption.None;
    }

    private GoalOption Use(double urgency, string why, Item item, string verb)
    {
        int id = item.Id;
        string name = item.Def.Name.ToLowerInvariant();
        return new GoalOption(urgency, why, _ => Steps(new ActStep($"{verb} the {name}",
            view => view.Self.Inventory.Find(id) is { Amount: > 0 } ? new UseItemAction(id) : null)));
    }
}

/// <summary>Thirst: something safe to drink from the pack (untreated only when it's bad), or fresh water within reach.</summary>
internal sealed class DrinkGoal : Goal
{
    public DrinkGoal() : base("drink", Drive.Survival)
    {
    }

    public override GoalOption Consider(BotView v)
    {
        int stage = v.Stage(NeedKind.Thirst);
        if (stage == 0 || v.Self.Needs is null)
            return GoalOption.None;
        double urgency = ByStage(stage, 0, 0.3, 0.55, 0.85, 1.0);
        string why = $"thirst {stage}";
        if (Drinkable(v, stage) is not null)
        {
            return new GoalOption(urgency, why, _ => Steps(new RepeatStep("drink from the pack",
                view => Drinkable(view, view.Stage(NeedKind.Thirst)) is { } drink ? new UseItemAction(drink.Id) : null,
                view => view.Stage(NeedKind.Thirst) == 0, most: 8)));
        }
        if (FreshWaterNear(v, out _))
        {
            return new GoalOption(urgency, why, _ => Steps(new RepeatStep("drink from the water here",
                view => FreshWaterNear(view, out Direction? toward) ? new DrinkFromAction(toward) : null,
                view => view.Stage(NeedKind.Thirst) == 0, most: 8)));
        }
        return new GoalOption(urgency, $"{why}, nothing to drink", null);
    }

    private static Item? Drinkable(BotView v, int stage) =>
        v.Find(i => Recipes.UseOf(i.Def) == ItemUse.Drink && !i.Unsafe)
        ?? (stage >= 2 ? v.Find(i => Recipes.UseOf(i.Def) == ItemUse.Drink) : null);

    /// <summary>Whether there's fresh water on the survivor's tile (<paramref name="direction"/> null) or the next one.</summary>
    internal static bool FreshWaterNear(BotView v, out Direction? direction)
    {
        TilePos at = v.Self.Position;
        direction = null;
        if (v.Sim.WaterSourceAt(at) == WaterSource.Fresh)
            return true;
        foreach (Direction d in Directions.All)
        {
            if (v.Sim.WaterSourceAt(at.Offset(d)) == WaterSource.Fresh)
            {
                direction = d;
                return true;
            }
        }
        return false;
    }
}

/// <summary>Hunger: food from the pack.</summary>
internal sealed class EatGoal : Goal
{
    public EatGoal() : base("eat", Drive.Survival)
    {
    }

    public override GoalOption Consider(BotView v)
    {
        int stage = v.Stage(NeedKind.Hunger);
        if (stage == 0 || v.Self.Needs is null)
            return GoalOption.None;
        double urgency = ByStage(stage, 0, 0.25, 0.5, 0.85);
        string why = $"hunger {stage}";
        if (Food(v) is null)
            return new GoalOption(urgency, $"{why}, nothing to eat", null);
        return new GoalOption(urgency, why, _ => Steps(new RepeatStep("eat from the pack",
            view => Food(view) is { } food ? new UseItemAction(food.Id) : null,
            view => view.Stage(NeedKind.Hunger) == 0, most: 4)));
    }

    private static Item? Food(BotView v) => v.Find(i => Recipes.UseOf(i.Def) == ItemUse.Eat);
}

/// <summary>Sleep: when worn out, or at night once tired enough, and only with nothing threatening in mind.</summary>
internal sealed class SleepGoal : Goal
{
    public SleepGoal() : base("sleep", Drive.Survival)
    {
    }

    public override GoalOption Consider(BotView v)
    {
        if (v.Self.Needs is not { } needs)
            return GoalOption.None;
        int stage = v.Stage(NeedKind.Sleep);
        bool night = v.Sim.SleepingHours(v.Self) && needs.Fatigue >= NeedRules.MinFatigueToSleep;
        double urgency = Math.Max(night ? 0.45 : 0, ByStage(stage, 0, 0.2, 0.6, 0.85, 1.0));
        if (urgency < 0.3)
            return GoalOption.None;
        string why = stage >= 2 ? $"sleep {stage}" : "night, and tired";
        if (v.Threat is not null)
            return new GoalOption(urgency, $"{why}, but there's danger about", null);
        if (v.Sim.SleepBlock(v.Self) is { } block)
            return new GoalOption(urgency, $"{why}, but {block}", null);
        return new GoalOption(urgency, why, _ => Steps(new SleepStep()));
    }
}

/// <summary>A threat in mind: how worrying it is (nearness and confidence), scaled by the personality's risk aversion.</summary>
internal sealed class FleeGoal : Goal
{
    /// <summary>Below this the bot keeps on with what it's doing.</summary>
    public const double Threshold = 0.3;

    public FleeGoal() : base("flee", Drive.Survival)
    {
    }

    public override GoalOption Consider(BotView v)
    {
        if (v.Threat is not { } threat)
            return GoalOption.None;
        double urgency = Math.Clamp(threat.Worry / 100.0 * v.Bot.Profile.RiskAversion, 0, 1);
        if (urgency < Threshold)
            return GoalOption.None;
        return new GoalOption(urgency, $"{threat.What} {FleeStep.Chebyshev(v.Self.Position, threat.At)} m away",
            _ => Steps(new FleeStep()));
    }
}

/// <summary>Nothing better to do: wait a game minute.</summary>
internal sealed class RestGoal : Goal
{
    public const double Urgency = 0.05;

    public RestGoal() : base("rest", Drive.Survival)
    {
    }

    /// <summary>Rest goes a game minute at a time (anything better interrupts between minutes), for half an hour at most.</summary>
    public const int MostMinutes = 30;

    public override GoalOption Consider(BotView v) =>
        new(Urgency, "nothing better to do", _ => Steps(new RepeatStep("wait a while",
            view => new WaitAction(WorldClock.TicksPerGameMinute), view => false, MostMinutes)));
}

/// <summary>
/// Exploration: the nearest unseen ground on its own map (the island's outline is known; what's on it isn't), within the
/// personality's range of where it landed; with all-seeing on, the nearest site it hasn't been to. Less after dark, by
/// the personality.
/// </summary>
internal sealed class ExploreGoal : Goal
{
    public const double BaseUrgency = 0.6;

    private int _cachedSeen = -1;
    private int _cachedSites = -1;
    private int _cachedUnreachable = -1;
    private (int Target, double X, double Y)? _cached;

    public ExploreGoal() : base("explore", Drive.Exploration)
    {
    }

    public override GoalOption Consider(BotView v)
    {
        if (v.Knowledge is not { } k || v.World is not { } world)
            return GoalOption.None;
        if (Target(v, k, world) is not { } target)
            return new GoalOption(0, "nowhere left to explore within range", null);
        double urgency = BaseUrgency * (v.Daylight ? 1 : v.Bot.Profile.NightExplore);
        if (v.Stage(NeedKind.Sleep) >= 1)
            urgency *= 0.7;
        if (urgency <= 0)
            return new GoalOption(0, "dark", null);
        var (hx, hy) = v.Island;
        double distance = Math.Sqrt((target.X - hx) * (target.X - hx) + (target.Y - hy) * (target.Y - hy));
        string place = $"{(v.Bot.AllSeeing ? "the unvisited " + world.Works.Sites[target.Target].KindName.ToLowerInvariant() : "unseen ground")} {distance:0} m {Compass(target.X - hx, target.Y - hy)}";
        int cell = target.Target;
        bool sites = v.Bot.AllSeeing;
        return new GoalOption(urgency, place, _ => new Plan(this,
            [new WalkStep(target.X, target.Y, $"walk to {place}", view => Reached(view, cell, sites))],
            why => v.Bot.MarkUnreachable(cell, sites)));
    }

    private static bool Reached(BotView view, int target, bool site) =>
        view.Knowledge is not { } k || (site ? k.Sites.Contains(target) : k.HasSeen(target));

    /// <summary>The target cell (or site index) and where it is; worked out again only when the map or the dead ends change.</summary>
    private (int Target, double X, double Y)? Target(BotView v, MapKnowledge k, IslandWorld world)
    {
        int unreachable = v.Bot.UnreachableCount;
        bool unchanged = _cachedSeen == k.SeenCount && _cachedSites == k.Sites.Count && _cachedUnreachable == unreachable;
        if (unchanged && (_cached is not { } kept || !Reached(v, kept.Target, v.Bot.AllSeeing)))
            return _cached; // nothing new on the map: the same target, or still none
        _cachedSeen = k.SeenCount;
        _cachedSites = k.Sites.Count;
        _cachedUnreachable = unreachable;
        _cached = v.Bot.AllSeeing ? NearestSite(v, k, world) : NearestUnseen(v, k, world);
        return _cached;
    }

    private static (int, double, double)? NearestUnseen(BotView v, MapKnowledge k, IslandWorld world)
    {
        IslandShape s = world.Shape;
        var (hx, hy) = v.Island;
        var (homeX, homeY) = v.Bot.Home;
        double radius = v.Bot.Profile.HomeRadiusM;
        int best = -1;
        double bestD = double.MaxValue;
        for (int i = 0; i < s.N; i++)
        {
            if (s.Land[i] == 0 || k.HasSeen(i) || v.Bot.IsUnreachable(i, false))
                continue;
            double x = s.CellX(i), y = s.CellY(i);
            if (!double.IsPositiveInfinity(radius) && (x - homeX) * (x - homeX) + (y - homeY) * (y - homeY) > radius * radius)
                continue;
            double d = (x - hx) * (x - hx) + (y - hy) * (y - hy);
            if (d < bestD)
            {
                bestD = d;
                best = i;
            }
        }
        return best < 0 ? null : (best, s.CellX(best), s.CellY(best));
    }

    private static (int, double, double)? NearestSite(BotView v, MapKnowledge k, IslandWorld world)
    {
        var (hx, hy) = v.Island;
        var (homeX, homeY) = v.Bot.Home;
        double radius = v.Bot.Profile.HomeRadiusM;
        int best = -1;
        double bestD = double.MaxValue;
        IReadOnlyList<Site> sites = world.Works.Sites;
        for (int i = 0; i < sites.Count; i++)
        {
            Site site = sites[i];
            if (k.Sites.Contains(i) || v.Bot.IsUnreachable(i, true))
                continue;
            if (!double.IsPositiveInfinity(radius) && (site.X - homeX) * (site.X - homeX) + (site.Y - homeY) * (site.Y - homeY) > radius * radius)
                continue;
            double d = (site.X - hx) * (site.X - hx) + (site.Y - hy) * (site.Y - hy);
            if (d < bestD)
            {
                bestD = d;
                best = i;
            }
        }
        return best < 0 ? null : (best, sites[best].X, sites[best].Y);
    }

    /// <summary>"north-east": the way from here (island y grows southwards).</summary>
    internal static string Compass(double dx, double dy)
    {
        if (Math.Abs(dx) < 1e-9 && Math.Abs(dy) < 1e-9)
            return "here";
        double angle = Math.Atan2(-dy, dx) * 180 / Math.PI; // 0 east, 90 north
        string[] names = ["east", "north-east", "north", "north-west", "west", "south-west", "south", "south-east"];
        int sector = (int)Math.Round(((angle % 360) + 360) % 360 / 45) % 8;
        return names[sector];
    }
}

/// <summary>
/// Missions: open leads in the journal (P6) and repairs the survivor knows are needed (the radio, the pump). Nothing yet
/// in D1: the drive is scored so its share of the run shows, and fills in with D3 (repairs) and D4 (leads).
/// </summary>
internal sealed class MissionGoal : Goal
{
    public MissionGoal() : base("missions", Drive.Missions)
    {
    }

    public override GoalOption Consider(BotView v) => GoalOption.None;
}

/// <summary>
/// Extraction: a way off the island the survivor knows and can use. Worth more the longer it's been here, up to full
/// weight at the personality's <see cref="PersonalityProfile.ExtractAfterHours"/>.
/// </summary>
internal sealed class ExtractGoal : Goal
{
    public ExtractGoal() : base("extract", Drive.Extraction)
    {
    }

    public override GoalOption Consider(BotView v)
    {
        if (v.Bot.KnownRoutes.Count == 0)
            return GoalOption.None;
        string route = v.Bot.KnownRoutes.Min(StringComparer.Ordinal)!;
        double after = v.Bot.Profile.ExtractAfterHours;
        double urgency = after <= 0 || v.HoursOnIsland >= after ? 1.0 : 0.3 + 0.7 * v.HoursOnIsland / after;
        return new GoalOption(urgency, $"knows the {route}", _ => Steps(new ExtractStep(route)));
    }
}
