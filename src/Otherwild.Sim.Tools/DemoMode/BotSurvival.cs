using Otherwild.Content;
using Otherwild.Sim.Actors;
using Otherwild.Sim.ContentIntegration;
using Otherwild.Sim.World;

namespace Otherwild.Sim.DemoMode;

/// <summary>
/// What the survival goals (D2) look for in the survivor's kit and memory, and the plan pieces they share: walking to
/// remembered water or a source, filling, treating and drinking, gathering, and the job steps at a fire.
/// </summary>
internal static class BotKit
{
    public static readonly ContentId Hatchet = new("otherwild:hatchet");
    public static readonly ContentId Pot = new("otherwild:cooking-pot");
    public static readonly ContentId RawFish = new("otherwild:reef-fish");
    public static readonly ContentId Fillet = new("otherwild:raw-fish-fillet");
    public static readonly ContentId Greens = new("otherwild:wild-greens");
    public static readonly ContentId BoilWater = new("otherwild:boil-water");
    public static readonly ContentId CookFish = new("otherwild:cook-reef-fish");
    public static readonly ContentId CookGreens = new("otherwild:cook-wild-greens");
    public static readonly ContentId FilletFish = new("otherwild:fillet-reef-fish");

    /// <summary>
    /// The hand recipes that make tinder with a knife (D2b), in the order it tries them: a coconut husk (poor fuel) first,
    /// then a stick, then a straight branch (the best wood of the three).
    /// </summary>
    public static readonly ContentId[] TinderRecipes =
    [
        new("otherwild:shred-coconut-husk"),
        new("otherwild:shave-stick-tinder"),
        new("otherwild:shave-branch-tinder"),
    ];

    /// <summary>How far it will walk for remembered water when thirsty, metres.</summary>
    public const double WaterRangeM = 2000;

    /// <summary>How far it will walk to top up its bottles when not yet thirsty.</summary>
    public const double RefillRangeM = 500;

    /// <summary>How far it will walk for a remembered food source when hungry.</summary>
    public const double FoodRangeM = 1500;

    /// <summary>How far it will walk to forage when not yet hungry.</summary>
    public const double ForageRangeM = 600;

    /// <summary>How far it will walk for firewood in the evening.</summary>
    public const double FuelRangeM = 800;

    /// <summary>A known cold pit this close is used rather than digging a new one.</summary>
    public const double PitRangeM = 25;

    /// <summary>
    /// A wood source it knows this close is where it makes camp (D2b): it walks there at nightfall, digs a pit beside it
    /// and gathers the wood as the fire needs it, so it needn't carry wood all day. Within this, it doesn't haul wood in
    /// the afternoon either.
    /// </summary>
    public const double CampSourceRangeM = 400;

    /// <summary>Fuel laid before lighting: two hours of fire and more (a log is 300 steps).</summary>
    public const int CampFuelSteps = 600;

    /// <summary>Less than this in the pit (tinder and wood together) and it doesn't bother lighting it.</summary>
    public const int LightFuelSteps = 150;

    public static IEnumerable<Item> Containers(BotView v) => v.Self.Inventory.All.Where(i => i.Def.Has(ItemHandlers.Refill));

    public static int WaterMl(BotView v) => Containers(v).Sum(i => i.Amount);

    public static int CapacityMl(BotView v) => Containers(v).Sum(i => i.Def.MaxAmount);

    public static Item? Tablets(BotView v) => v.Find(i => i.Def.Has(ItemHandlers.TreatWater));

    public static bool HasUnsafeWater(BotView v) => v.Find(i => i.Unsafe && i.Def.Has(ItemHandlers.Refill)) is not null;

    public static bool Has(BotView v, ContentId kind) => v.Self.Inventory.Has(kind);

    /// <summary>A lighter or matches with a light left in them.</summary>
    public static ContentId? Flame(BotView v) => v.Find(i => i.Def.Has(ItemHandlers.Flame))?.Kind;

    public static Item? Tinder(BotView v) => v.Find(i => PitRules.FuelOf(i.Kind) is { Tinder: true });

    public static Item? Wood(BotView v) => v.Find(i => PitRules.FuelOf(i.Kind) is { Tinder: false });

    /// <summary>The fire steps its carried wood (not tinder) would give.</summary>
    public static int WoodSteps(BotView v) => v.Self.Inventory.All
        .Where(i => i.Amount > 0 && PitRules.FuelOf(i.Kind) is { Tinder: false })
        .Sum(i => PitRules.FuelOf(i.Kind)!.Value.Steps * (i.Def.Stacks ? i.Amount : 1));

    /// <summary>Pieces of food it carries that can be eaten as they are.</summary>
    public static int EdibleCount(BotView v) => v.Self.Inventory.All
        .Where(i => i.Amount > 0 && Recipes.UseOf(i.Def) == ItemUse.Eat)
        .Sum(i => i.Def.Stacks ? i.Amount : 1);

    public static bool IsEdible(Simulation sim, ContentId kind) => sim.Catalog.Find(kind) is { } def && Recipes.UseOf(def) == ItemUse.Eat;

    public static bool CanGather(BotView v, KnownSource s) => s.Tool is not { } tool || v.Self.Inventory.Has(tool);

    public static bool GivesFood(BotView v, KnownSource s) => s.Yields.Any(y => IsEdible(v.Sim, y));

    public static bool GivesFuel(KnownSource s) => s.Yields.Any(y => PitRules.FuelOf(y) is not null);

    public static bool GivesTinder(KnownSource s) => s.Yields.Any(y => PitRules.FuelOf(y) is { Tinder: true });

    /// <summary>Whether a source gives wood (fuel that isn't tinder): driftwood, branches.</summary>
    public static bool GivesWood(KnownSource s) => s.Yields.Any(y => PitRules.FuelOf(y) is { Tinder: false });

    /// <summary>The first tinder recipe it can make now with what it carries, or null.</summary>
    public static RecipeDefinition? TinderRecipe(BotView v)
    {
        foreach (ContentId id in TinderRecipes)
        {
            if (HandRecipe(v, id) is { } recipe && v.Sim.ProcessRefusal(v.Self, recipe) is null)
                return recipe;
        }
        return null;
    }

    /// <summary>Whether it carries tinder or can make some now.</summary>
    public static bool HasTinderMeans(BotView v) => Tinder(v) is not null || TinderRecipe(v) is not null;

    /// <summary>Whether gathering from a source could give it tinder: tinder itself, or something it has the tools to make tinder from.</summary>
    public static bool TinderFrom(BotView v, KnownSource s) =>
        GivesTinder(s) || s.Yields.Any(kind => TinderRecipes.Any(id => HandRecipe(v, id) is { } recipe
            && recipe.Inputs.Count > 0 && recipe.Inputs[0].Item == kind && recipe.Tools.All(t => v.Self.Inventory.Has(t.Item))));

    /// <summary>The nearest wood source it knows and can gather from, close enough to make camp at, or null.</summary>
    public static KnownSource? CampSource(BotView v)
    {
        var (x, y) = v.Island;
        return v.Bot.Memory.NearestSource(x, y, v.Now, s => CanGather(v, s) && GivesWood(s), CampSourceRangeM);
    }

    public static double Distance(BotView v, double x, double y)
    {
        var (hx, hy) = v.Island;
        return Math.Sqrt((x - hx) * (x - hx) + (y - hy) * (y - hy));
    }

    /// <summary>"420 m north-east".</summary>
    public static string Bearing(BotView v, double x, double y)
    {
        var (hx, hy) = v.Island;
        return $"{Distance(v, x, y):0} m {ExploreGoal.Compass(x - hx, y - hy)}";
    }

    /// <summary>The fire pit on the survivor's tile or one beside it, or null.</summary>
    public static FirePit? PitWithinReach(BotView v)
    {
        TilePos at = v.Self.Position;
        for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
                if (v.Sim.PitAt(new TilePos(at.X + dx, at.Y + dy)) is { } pit)
                    return pit;
        return null;
    }

    /// <summary>The way from the survivor to a tile beside it, or null if it isn't beside it.</summary>
    public static Direction? WayTo(BotView v, TilePos tile)
    {
        int dx = tile.X - v.Self.Position.X, dy = tile.Y - v.Self.Position.Y;
        return Math.Max(Math.Abs(dx), Math.Abs(dy)) == 1 ? Directions.FromDelta(dx, dy) : null;
    }

    public static bool Burning(BotView v, FirePit pit) => v.Sim.TileOf(pit) is { } t && v.Sim.FireAt(t) is not null;

    /// <summary>A burning fire pit within reach.</summary>
    public static bool FireAtHand(BotView v) => PitWithinReach(v) is { } pit && Burning(v, pit);

    // ---------- plan pieces ----------

    public static PlanStep WalkToWater(BotView v, (long X, long Y) spot) =>
        new WalkStep(spot.X + 0.5, spot.Y + 0.5, $"walk to the water {Bearing(v, spot.X, spot.Y)}", view => DrinkGoal.FreshWaterNear(view, out _));

    public static PlanStep WalkToSource(BotView v, KnownSource s)
    {
        int index = s.Index;
        return new WalkStep(s.X + 0.5, s.Y + 0.5, $"walk to the {s.Name} {Bearing(v, s.X, s.Y)}",
            view => view.Sim.SourcesWithinReach(view.Self).Any(r => r.Index == index));
    }

    /// <summary>Fills every bottle and canteen that isn't full, from the water on its tile or beside it (untreated).</summary>
    public static PlanStep FillAll() => new RepeatStep("fill the bottles",
        view => DrinkGoal.FreshWaterNear(view, out Direction? toward)
            && Containers(view).FirstOrDefault(i => i.Amount < i.Def.MaxAmount) is { } empty
                ? new FillAction(empty.Id, toward)
                : null,
        view => !Containers(view).Any(i => i.Amount < i.Def.MaxAmount),
        most: 6);

    /// <summary>A tablet in each untreated bottle while tablets last.</summary>
    public static PlanStep TreatAll() => new RepeatStep("treat the water",
        view => HasUnsafeWater(view) && Tablets(view) is { } tablet ? new UseItemAction(tablet.Id) : null,
        view => !HasUnsafeWater(view) || Tablets(view) is null,
        most: 6);

    /// <summary>Drinks safe water from the pack until no longer thirsty.</summary>
    public static PlanStep DrinkPack() => new RepeatStep("drink from the pack",
        view => DrinkGoal.Drinkable(view, 0) is { } drink ? new UseItemAction(drink.Id) : null,
        view => view.Stage(NeedKind.Thirst) == 0,
        most: 8);

    /// <summary>Drinks straight from the water beside it (untreated) until no longer thirsty.</summary>
    public static PlanStep DrinkThere() => new RepeatStep("drink from the water",
        view => DrinkGoal.FreshWaterNear(view, out Direction? toward) ? new DrinkFromAction(toward) : null,
        view => view.Stage(NeedKind.Thirst) == 0,
        most: 8);

    /// <summary>
    /// At the water: with tablets and bottles, fill, treat and drink safe; without, drink from the water itself and fill
    /// up for later.
    /// </summary>
    public static IEnumerable<PlanStep> AtTheWater(BotView v, bool drink)
    {
        bool treat = Tablets(v) is not null && CapacityMl(v) > 0;
        if (treat)
        {
            yield return FillAll();
            yield return TreatAll();
            if (drink)
                yield return DrinkPack();
            yield break;
        }
        if (drink)
            yield return DrinkThere();
        if (CapacityMl(v) > 0)
            yield return FillAll();
    }

    /// <summary>When a walk to a source fails, it's left alone for a day, as if picked clean.</summary>
    public static Action<string> GiveUpOn(BotView v, KnownSource source)
    {
        long now = v.Now;
        return failed =>
        {
            if (CouldntGetThere(failed))
                source.EmptyUntil = now + GatherStep.EmptyForTicks;
        };
    }

    /// <summary>Whether a failed walk means the place can't be reached (rather than something else going wrong).</summary>
    public static bool CouldntGetThere(string why) =>
        why.Contains("way there", StringComparison.Ordinal) || why.Contains("no progress", StringComparison.Ordinal);

    public static RecipeDefinition? StationRecipe(BotView v, ContentId id) => v.Sim.StationRecipes.FirstOrDefault(r => r.Id == id);

    public static RecipeDefinition? HandRecipe(BotView v, ContentId id) => v.Sim.HandRecipes.FirstOrDefault(r => r.Id == id);

    /// <summary>Start a job at a station, wait for it while the fire burns (three game hours at most), take what it made.</summary>
    public static IEnumerable<PlanStep> Job(RecipeDefinition recipe, string station, int? itemId, string what)
    {
        ContentId id = recipe.Id;
        yield return new ActStep(what, view =>
            view.Sim.JobAt(station) is null && view.Sim.JobRefusal(view.Self, recipe, station, itemId) is null
                ? new StartJobAction(id, station, itemId)
                : null);
        yield return new WaitUntilStep("wait for it", view => view.Sim.JobAt(station) is { Done: true },
            3 * WorldClock.TicksPerGameHour, view => view.Sim.JobAt(station) is null ? "the job is gone" : null);
        yield return Collect(station);
    }

    public static PlanStep Collect(string station) => new ActStep("take what's ready",
        view => view.Sim.JobAt(station) is { Done: true } ? new CollectJobAction(station) : null);
}

/// <summary>
/// Thirst: something safe to drink from the pack (untreated only when it's bad); else fresh water on its tile or the
/// next; else the nearest water it remembers, walked to. At the water it fills its bottles too, and with tablets it
/// treats them and drinks safe.
/// </summary>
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
        if (BotKit.HasUnsafeWater(v) && BotKit.Tablets(v) is not null)
            return new GoalOption(urgency, $"{why}, untreated water carried", _ => Steps(BotKit.TreatAll(), BotKit.DrinkPack()));
        if (FreshWaterNear(v, out _))
            return new GoalOption(urgency, why, view => new Plan(this, BotKit.AtTheWater(view, drink: true)));
        var (x, y) = v.Island;
        if (v.Bot.Memory.NearestWater(x, y, BotKit.WaterRangeM) is { } spot)
        {
            return new GoalOption(urgency, $"{why}, water known {BotKit.Bearing(v, spot.X, spot.Y)}", view => new Plan(this,
                [BotKit.WalkToWater(view, spot), .. BotKit.AtTheWater(view, drink: true)],
                failed => { if (BotKit.CouldntGetThere(failed)) view.Bot.Memory.ForgetWater(spot.X, spot.Y); }));
        }
        return new GoalOption(urgency, $"{why}, nothing to drink and no water known", null);
    }

    /// <summary>Something to drink in the pack: safe water, or untreated once thirst reaches stage 2 and there are no tablets to treat it.</summary>
    internal static Item? Drinkable(BotView v, int stage) =>
        v.Find(i => Recipes.UseOf(i.Def) == ItemUse.Drink && !i.Unsafe)
        ?? (stage >= 2 && BotKit.Tablets(v) is null ? v.Find(i => Recipes.UseOf(i.Def) == ItemUse.Drink) : null);

    /// <summary>Whether there's fresh water on the survivor's tile (<paramref name="direction"/> null) or the next.</summary>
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

/// <summary>
/// Not thirsty yet, but the bottles are under half full: top them up at water it's beside or remembers close by
/// (treating them if it has tablets). More urgent the emptier they are.
/// </summary>
internal sealed class RefillGoal : Goal
{
    public RefillGoal() : base("refill water", Drive.Survival)
    {
    }

    public override GoalOption Consider(BotView v)
    {
        if (v.Self.Needs is null || v.Stage(NeedKind.Thirst) > 0)
            return GoalOption.None;
        int capacity = BotKit.CapacityMl(v);
        if (capacity <= 0)
            return GoalOption.None;
        double full = BotKit.WaterMl(v) / (double)capacity;
        if (full >= 0.5)
            return GoalOption.None;
        double urgency = 0.2 + 0.3 * (1 - full / 0.5);
        string why = $"bottles {full:P0} full";
        if (DrinkGoal.FreshWaterNear(v, out _))
            return new GoalOption(urgency, why, view => new Plan(this, BotKit.AtTheWater(view, drink: false)));
        var (x, y) = v.Island;
        if (v.Bot.Memory.NearestWater(x, y, BotKit.RefillRangeM) is { } spot)
        {
            return new GoalOption(urgency, $"{why}, water {BotKit.Bearing(v, spot.X, spot.Y)}", view => new Plan(this,
                [BotKit.WalkToWater(view, spot), .. BotKit.AtTheWater(view, drink: false)],
                failed => { if (BotKit.CouldntGetThere(failed)) view.Bot.Memory.ForgetWater(spot.X, spot.Y); }));
        }
        return GoalOption.None;
    }
}

/// <summary>
/// Hunger: food from the pack; else the nearest food source it remembers and can harvest (a palm stand, with a hatchet),
/// walked to, gathered from, and eaten from.
/// </summary>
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
        if (BotKit.EdibleCount(v) > 0)
            return new GoalOption(urgency, why, _ => Steps(EatFromPack()));
        var (x, y) = v.Island;
        if (v.Bot.Memory.NearestSource(x, y, v.Now, s => BotKit.CanGather(v, s) && BotKit.GivesFood(v, s), BotKit.FoodRangeM) is { } source)
        {
            return new GoalOption(urgency, $"{why}, food at the {source.Name} {BotKit.Bearing(v, source.X, source.Y)}", view => new Plan(this,
                [BotKit.WalkToSource(view, source), new GatherStep(source.Index, source.Name), EatFromPack()], BotKit.GiveUpOn(view, source)));
        }
        return new GoalOption(urgency, $"{why}, nothing to eat and no food known", null);
    }

    internal static PlanStep EatFromPack() => new RepeatStep("eat from the pack",
        view => view.Find(i => Recipes.UseOf(i.Def) == ItemUse.Eat) is { } food ? new UseItemAction(food.Id) : null,
        view => view.Stage(NeedKind.Hunger) == 0,
        most: 4);
}

/// <summary>Not hungry yet, but little food carried: in daylight, gather from a food source it remembers close by.</summary>
internal sealed class ForageGoal : Goal
{
    /// <summary>It forages while it carries fewer pieces of food than this.</summary>
    public const int FewPieces = 2;

    public ForageGoal() : base("forage", Drive.Survival)
    {
    }

    public override GoalOption Consider(BotView v)
    {
        if (v.Self.Needs is null || v.Stage(NeedKind.Hunger) > 0 || !v.Daylight || BotKit.EdibleCount(v) >= FewPieces)
            return GoalOption.None;
        var (x, y) = v.Island;
        if (v.Bot.Memory.NearestSource(x, y, v.Now, s => BotKit.CanGather(v, s) && BotKit.GivesFood(v, s), BotKit.ForageRangeM) is not { } source)
            return GoalOption.None;
        return new GoalOption(0.25, $"little food carried, the {source.Name} {BotKit.Bearing(v, source.X, source.Y)}", view => new Plan(this,
            [BotKit.WalkToSource(view, source), new GatherStep(source.Index, source.Name)], BotKit.GiveUpOn(view, source)));
    }
}

/// <summary>
/// From mid-afternoon, with a light to make fire, ready for the night's fire. No tinder and no way to make it (a knife
/// and a husk, stick or branch): gather from a source it remembers that gives tinder. Too little wood: gather from a
/// wood source it remembers (a line of driftwood, with a hatchet), but only when no wood source is close enough to make
/// camp at (D2b), since it would rather gather that wood at the fire than carry it about.
/// </summary>
internal sealed class FuelGoal : Goal
{
    /// <summary>The hour from which it thinks about the night's fire.</summary>
    public const int FromHour = 15;

    public FuelGoal() : base("gather firewood", Drive.Survival)
    {
    }

    public override GoalOption Consider(BotView v)
    {
        int hour = v.Sim.Clock is { } clock ? clock.Hour(v.Now) : 12;
        if (v.Daylight && hour < FromHour || BotKit.Flame(v) is null || BotKit.FireAtHand(v))
            return GoalOption.None;
        KnownSource? camp = BotKit.CampSource(v);
        bool noTinder = !BotKit.HasTinderMeans(v) && (camp is null || !BotKit.TinderFrom(v, camp));
        bool fewWood = camp is null && BotKit.WoodSteps(v) < BotKit.CampFuelSteps;
        if (!noTinder && !fewWood)
            return GoalOption.None;
        var (x, y) = v.Island;
        if (v.Bot.Memory.NearestSource(x, y, v.Now,
            s => BotKit.CanGather(v, s) && (noTinder ? BotKit.TinderFrom(v, s) : BotKit.GivesWood(s)), BotKit.FuelRangeM) is not { } source)
            return GoalOption.None;
        return new GoalOption(0.35, $"{(noTinder ? "no tinder" : "too little wood")} for the night, the {source.Name} {BotKit.Bearing(v, source.X, source.Y)}",
            view => new Plan(this, [BotKit.WalkToSource(view, source), new GatherStep(source.Index, source.Name)], BotKit.GiveUpOn(view, source)));
    }
}

/// <summary>
/// After dark with no fire at hand and a light to make one. With a wood source it knows close by (D2b): walk there, dig a
/// pit beside it (or use one already there), and lay the fire in stages, gathering wood as it's needed and keeping back
/// what it carried until the source is picked clean. Otherwise, with tinder (or the means to make it) and wood carried:
/// use a cold pit it knows close by, or dig one beside it, and lay what it carries. Then light it. A pit fire spreads to
/// nothing, so it can sleep beside it.
/// </summary>
internal sealed class CampGoal : Goal
{
    public CampGoal() : base("make camp", Drive.Survival)
    {
    }

    public override GoalOption Consider(BotView v)
    {
        if (v.Self.Needs is null || v.Daylight && !v.Sim.SleepingHours(v.Self) || v.Threat is not null || BotKit.FireAtHand(v))
            return GoalOption.None;
        if (BotKit.Flame(v) is null)
            return new GoalOption(0.5, "night, without a light to make a fire", null);
        if (BotKit.CampSource(v) is { } source && (BotKit.HasTinderMeans(v) || BotKit.TinderFrom(v, source)))
        {
            return new GoalOption(0.55, $"night, wood to gather at the {source.Name} {BotKit.Bearing(v, source.X, source.Y)}",
                view => new Plan(this, StagedSteps(view, source), NoCampAt(view, source)));
        }
        if (!BotKit.HasTinderMeans(v) || BotKit.Wood(v) is null)
            return new GoalOption(0.5, "night, without the makings of a fire (tinder and wood, or wood to gather close by)", null);
        var (x, y) = v.Island;
        (long X, long Y)? cold = null;
        double best = BotKit.PitRangeM * BotKit.PitRangeM;
        foreach (var pit in v.Bot.Memory.Pits)
        {
            double d = (pit.X - x) * (pit.X - x) + (pit.Y - y) * (pit.Y - y);
            if (d <= best && !v.Sim.Pits.Any(p => p.X == pit.X && p.Y == pit.Y && BotKit.Burning(v, p)))
            {
                best = d;
                cold = pit;
            }
        }
        return new GoalOption(0.55, cold is { } c ? $"night, a cold pit {BotKit.Bearing(v, c.X, c.Y)}" : "night, and the makings of a fire",
            view => new Plan(this, CampSteps(view, cold)));
    }

    /// <summary>
    /// When a staged camp fails short of lighting (no way there, nowhere to dig, too little to lay), the source is left
    /// alone for a day so the next try falls back on what it carries. A fire that didn't catch is just tried again.
    /// </summary>
    private static Action<string> NoCampAt(BotView v, KnownSource source)
    {
        long now = v.Now;
        return failed =>
        {
            if (!failed.Contains("didn't catch", StringComparison.Ordinal))
                source.EmptyUntil = Math.Max(source.EmptyUntil, now + GatherStep.EmptyForTicks);
        };
    }

    private static IEnumerable<PlanStep> StagedSteps(BotView v, KnownSource source)
    {
        int index = source.Index;
        yield return BotKit.WalkToSource(v, source);
        yield return new StepOffStep("step off the pit", view => view.Sim.PitAt(view.Self.Position) is not null);
        yield return new RepeatStep("dig a fire pit beside it",
            view => DigWay(view, view.Sim.Sources?.At(index) is { } s ? view.Sim.SpotOf(s) : null) is { } way ? new DigPitAction(way) : null,
            view => BotKit.PitWithinReach(view) is not null, most: 1);
        yield return new FuelPitStep($"lay a fire from the {source.Name}", index);
        foreach (PlanStep step in LightIt())
            yield return step;
    }

    private static IEnumerable<PlanStep> CampSteps(BotView v, (long X, long Y)? cold)
    {
        if (cold is { } pit)
        {
            yield return new WalkStep(pit.X + 0.5, pit.Y + 0.5, $"walk to the fire pit {BotKit.Bearing(v, pit.X, pit.Y)}",
                view => BotKit.PitWithinReach(view) is not null);
            yield return new StepOffStep("step off the pit", view => view.Sim.PitAt(view.Self.Position) is not null);
        }
        else
        {
            yield return new ActStep("dig a fire pit beside it", view => DigWay(view, null) is { } way ? new DigPitAction(way) : null);
        }
        yield return new FuelPitStep("lay tinder and wood", null);
        foreach (PlanStep step in LightIt())
            yield return step;
    }

    private static IEnumerable<PlanStep> LightIt()
    {
        yield return new ActStep("light it", view =>
            BotKit.PitWithinReach(view) is { } p && view.Sim.TileOf(p) is { } t && BotKit.WayTo(view, t) is { } way
            && BotKit.Flame(view) is { } flame
                ? new IgniteAction(way, flame)
                : null);
        yield return new WaitUntilStep("see it catch", view => BotKit.FireAtHand(view), 0,
            view => BotKit.FireAtHand(view) ? null : "it didn't catch");
    }

    /// <summary>A tile beside the survivor a pit can be dug in, away from water, anyone standing there and a source's spot.</summary>
    private static Direction? DigWay(BotView v, TilePos? keepClear)
    {
        foreach (Direction d in Directions.All)
        {
            TilePos t = v.Self.Position.Offset(d);
            if (v.Sim.Map.InBounds(t) && t != keepClear && v.Sim.WaterSourceAt(t) == WaterSource.None && v.Sim.ActorAt(t) is null
                && v.Sim.DigRefusal(v.Self, t) is null)
                return d;
        }
        return null;
    }
}

/// <summary>
/// At a burning pit with a cooking pot: take a finished job; boil untreated water when it has no tablets; fillet a fish
/// (by hand, with a knife); cook fillets or greens when hungry.
/// </summary>
internal sealed class CookGoal : Goal
{
    public CookGoal() : base("cook", Drive.Survival)
    {
    }

    public override GoalOption Consider(BotView v)
    {
        if (v.Self.Needs is null)
            return GoalOption.None;
        // a finished job within reach: take it, whoever started it
        foreach (StationPlace place in v.Sim.StationsWithinReach(v.Self))
        {
            if (v.Sim.JobAt(place.Key) is { Done: true })
            {
                string key = place.Key;
                return new GoalOption(0.5, $"something ready at {place.Name}", _ => Steps(BotKit.Collect(key)));
            }
        }
        int hunger = v.Stage(NeedKind.Hunger);
        if (hunger >= 1 && BotKit.Has(v, BotKit.RawFish) && BotKit.HandRecipe(v, BotKit.FilletFish) is { } fillet
            && v.Sim.ProcessRefusal(v.Self, fillet) is null)
        {
            ContentId id = fillet.Id;
            return new GoalOption(0.3, "a fish to fillet", _ => Steps(new ActStep("fillet the fish", view => new ProcessAction(id))));
        }
        if (!BotKit.Has(v, BotKit.Pot) || !BotKit.FireAtHand(v) || BotKit.PitWithinReach(v) is not { } pit)
            return GoalOption.None;
        string station = Simulation.PitStation(pit);
        if (v.Sim.JobAt(station) is not null)
            return GoalOption.None;
        if (BotKit.HasUnsafeWater(v) && BotKit.Tablets(v) is null && BotKit.StationRecipe(v, BotKit.BoilWater) is { } boil
            && Simulation.WaterToBoil(v.Self) is { } water && v.Sim.JobRefusal(v.Self, boil, station, water.Id) is null)
        {
            int waterId = water.Id;
            return new GoalOption(v.Stage(NeedKind.Thirst) >= 2 ? 0.6 : 0.4, "untreated water and no tablets",
                _ => new Plan(this, BotKit.Job(boil, station, waterId, $"boil the water in the {water.Def.Name}")));
        }
        if (hunger >= 1)
        {
            foreach (ContentId id in new[] { BotKit.CookFish, BotKit.CookGreens })
            {
                if (BotKit.StationRecipe(v, id) is { } recipe && v.Sim.JobRefusal(v.Self, recipe, station) is null)
                    return new GoalOption(0.45, $"hunger {hunger}, something to cook",
                        _ => new Plan(this, BotKit.Job(recipe, station, null, $"cook: {recipe.Name.ToLowerInvariant()}")));
            }
        }
        return GoalOption.None;
    }
}

/// <summary>
/// A threat in mind: how worrying it is (nearness and confidence), scaled by the personality's risk aversion. With the
/// threat still well off and cover close by (dense jungle, or under a roof), it hides there and keeps still until the
/// threat is out of mind; otherwise it runs.
/// </summary>
internal sealed class FleeGoal : Goal
{
    /// <summary>Below this the bot keeps on with what it's doing.</summary>
    public const double Threshold = 0.3;

    /// <summary>It hides only from a threat at least this far, in tiles; nearer, it runs.</summary>
    public const int HideFromTiles = 12;

    /// <summary>How far it looks for cover, in tiles.</summary>
    public const int CoverWithinTiles = 8;

    /// <summary>How long it keeps still in cover before thinking again: five game minutes.</summary>
    public const long KeepStillTicks = 5 * WorldClock.TicksPerGameMinute;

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
        int distance = FleeStep.Chebyshev(v.Self.Position, threat.At);
        string why = $"{threat.What} {distance} m away";
        if (distance >= HideFromTiles && Cover(v, threat.At) is { } spot)
        {
            var (ox, oy) = v.Sim.IslandOrigin;
            long sx = ox + spot.X, sy = oy + spot.Y;
            string kind = v.Sim.Map.IsIndoor(spot) ? "indoors" : "in the thick jungle";
            return new GoalOption(urgency, why, _ => Steps(
                new WalkStep(sx + 0.5, sy + 0.5, $"hide {kind}",
                    view => view.Sim.IslandOrigin.X + view.Self.Position.X == sx && view.Sim.IslandOrigin.Y + view.Self.Position.Y == sy,
                    tolerance: 0),
                new WaitUntilStep("keep still", view => view.Threat is null, KeepStillTicks,
                    view => view.Threat is { } t && FleeStep.Chebyshev(view.Self.Position, t.At) < HideFromTiles / 2 ? "it came too close" : null)));
        }
        return new GoalOption(urgency, why, _ => Steps(new FleeStep()));
    }

    /// <summary>The nearest tile of cover within reach that isn't towards the threat, or null.</summary>
    private static TilePos? Cover(BotView v, TilePos threat)
    {
        TilePos at = v.Self.Position;
        int gap = FleeStep.Chebyshev(at, threat);
        TilePos? best = null;
        int bestD = int.MaxValue;
        for (int dy = -CoverWithinTiles; dy <= CoverWithinTiles; dy++)
        {
            for (int dx = -CoverWithinTiles; dx <= CoverWithinTiles; dx++)
            {
                var t = new TilePos(at.X + dx, at.Y + dy);
                if (!v.Sim.Map.InBounds(t) || v.Sim.Map.CoverAt(t).BlocksMovement || v.Sim.ActorAt(t) is not null && t != at)
                    continue;
                if (v.Sim.Cover[t] != CoverType.DenseJungle && !v.Sim.Map.IsIndoor(t))
                    continue;
                if (FleeStep.Chebyshev(t, threat) < gap - 2)
                    continue;
                int d = Math.Max(Math.Abs(dx), Math.Abs(dy));
                if (d < bestD)
                {
                    bestD = d;
                    best = t;
                }
            }
        }
        return best;
    }
}
