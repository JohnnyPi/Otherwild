using Otherwild.Content;
using Otherwild.Sim.Actors;
using Otherwild.Sim.Core;
using Otherwild.Sim.Events;
using Otherwild.Sim.World;

namespace Otherwild.Sim;

/// <summary>
/// Gear condition in play (P5c). Before gear works, <see cref="GearRefusal"/>: a broken piece won't; a damaged one
/// may fail this once; from 25 down each use may break it, likelier the lower it is. After it works,
/// <see cref="WearGear"/> takes off what the use costs (<see cref="ConditionRules.WearTenths"/>: the action, what the
/// gear is made of, what it works against). Rolls come from the stream <c>condition:&lt;item&gt;:&lt;tick&gt;</c>, so a
/// save and reload rolls the same. Repairs are station jobs (<c>process.repair</c>, Simulation.Jobs).
/// </summary>
public sealed partial class Simulation
{
    /// <summary>A piece of gear failed this once (it may work next time).</summary>
    public event Action<Actor, Item>? GearFailed;

    /// <summary>A piece of gear broke: it won't work until it's repaired. The actor is null when no one was using it.</summary>
    public event Action<Actor?, Item>? GearBroke;

    /// <summary>A piece of gear wore into a lower band (worn, damaged, failing).</summary>
    public event Action<Actor?, Item, ConditionBand>? GearWorn;

    /// <summary>A repair job lifted a piece of gear a band: the job, the gear, the band it was in.</summary>
    public event Action<StationJob, Item, ConditionBand>? ItemRepaired;

    /// <summary>
    /// Whether a piece of gear works for this use: null if it does, or what happened if not ("the flashlight is broken",
    /// "the flashlight fails", "the flashlight breaks"). A failure or a break is rolled here, so call it once, when the
    /// use is otherwise sure to go ahead.
    /// </summary>
    internal string? GearRefusal(Actor actor, Item item)
    {
        if (!item.HasCondition)
            return null;
        string name = item.Def.Name;
        if (item.Broken)
            return $"the {name} is broken";
        int condition = item.Condition;
        int breaks = ConditionRules.BreakPercent(condition), fails = ConditionRules.FailPercent(condition);
        if (breaks == 0 && fails == 0)
            return null;
        Rng roll = Rng.Fork($"condition:{item.Id}:{CurrentTick}");
        if (breaks > 0 && roll.Chance(breaks, 100))
        {
            item.Broken = true;
            Emit(new GearBrokePayload(actor, item));
            return $"the {name} breaks";
        }
        if (fails > 0 && roll.Chance(fails, 100))
        {
            Emit(new GearFailedPayload(actor, item));
            return $"the {name} fails";
        }
        return null;
    }

    /// <summary>
    /// Wears a piece of gear by one use: <paramref name="action"/>, against work <paramref name="againstPercent"/> as hard
    /// as ordinary. Worn to nothing, it breaks.
    /// </summary>
    internal void WearGear(Actor? actor, Item item, WearAction action, int againstPercent = 100)
    {
        if (item.Def.Condition is not { } spec || item.Broken)
            return;
        int tenths = ConditionRules.WearTenths(action, spec.Material, againstPercent);
        if (tenths <= 0)
            return;
        ConditionBand before = item.Band;
        item.ConditionTenths = Math.Max(0, item.ConditionTenths - tenths);
        if (item.ConditionTenths == 0)
        {
            item.Broken = true;
            Emit(new GearBrokePayload(actor, item));
        }
        else if (item.Band != before)
            Emit(new GearWornPayload(actor, item, item.Band));
    }

    /// <summary>
    /// Sets a piece of gear's condition (0–100), whether it's broken, and its age: for scenarios, the debug panel and
    /// tests. Play changes condition only by use, age and repair. Does nothing to what has no condition.
    /// </summary>
    public void SetItemCondition(Item item, int condition, bool broken = false, int? ageYears = null)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (!item.HasCondition)
            return;
        item.ConditionTenths = Math.Clamp(condition, 0, 100) * 10;
        item.Broken = broken;
        if (ageYears is int years)
            item.AgeYears = Math.Max(0, years);
    }

    /// <summary>The best carried piece of a kind that isn't broken: the one in the best condition (the first of equals).</summary>
    public static Item? UsableTool(Actor actor, ContentId kind)
    {
        ArgumentNullException.ThrowIfNull(actor);
        Item? best = null;
        foreach (Item item in actor.Inventory.All)
            if (item.Kind == kind && !item.Broken && (!item.Def.Stacks || item.Amount > 0) && (best is null || item.ConditionTenths > best.ConditionTenths))
                best = item;
        return best;
    }

    /// <summary>How many of a kind an actor carries that aren't broken (a stack counts its amount).</summary>
    public static int UsableCount(Actor actor, ContentId kind)
    {
        ArgumentNullException.ThrowIfNull(actor);
        return actor.Inventory.All.Where(i => i.Kind == kind && !i.Broken).Sum(i => i.Def.Stacks ? i.Amount : 1);
    }

    /// <summary>Why a recipe's tools won't do, or null: "you need a soldering iron", or "your soldering iron is broken".</summary>
    private string? ToolsRefusal(Actor actor, IReadOnlyList<ItemQuantity> tools)
    {
        foreach (ItemQuantity tool in tools)
        {
            if (UsableCount(actor, tool.Item) >= tool.Quantity)
                continue;
            return actor.Inventory.Count(tool.Item) >= tool.Quantity
                ? $"your {Catalog.Of(tool.Item).Name} is broken"
                : $"you need {Quantity(tool.Item, tool.Quantity)}";
        }
        return null;
    }
}
