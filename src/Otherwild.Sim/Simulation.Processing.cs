using Otherwild.Content;
using Otherwild.Sim.Actors;
using Otherwild.Sim.Events;
using Otherwild.Sim.World;

namespace Otherwild.Sim;

/// <summary>
/// Processing (P5b): recipes from the content packs. P5b-1 brings the hand recipes (<c>STN-HAND</c>): worked at
/// once, wherever you are, with what you carry: split a coconut, fillet a fish, twist cordage, weave a mat. Inputs
/// are used up (and the water the recipe takes, step 2.3), tools kept, outputs and byproducts made. Timed jobs at a station (cooking and boiling at a fire pit,
/// salvage and tape at the yard's benches) are in Simulation.Jobs (P5b-2).
/// </summary>
public sealed partial class Simulation
{
    /// <summary>Your own hands: the station of every recipe worked at once, anywhere.</summary>
    public static readonly ContentId HandStation = new("otherwild:STN-HAND");

    /// <summary>The handler of a recipe that makes new things from others.</summary>
    public const string TransformHandler = "process.transform";

    private IReadOnlyList<RecipeDefinition>? _handRecipes;

    /// <summary>Someone worked a recipe: what it made, and whether some went on the ground (no room to carry it).</summary>
    public event Action<Actor, RecipeDefinition, IReadOnlyList<GatheredYield>, bool>? RecipeMade;

    /// <summary>The recipes worked by hand, in ID order: the runtime-ready transforms at <see cref="HandStation"/>.</summary>
    public IReadOnlyList<RecipeDefinition> HandRecipes => _handRecipes ??= Session.Content.All<RecipeDefinition>()
        .Where(r => r.Station == HandStation && r.Handler == TransformHandler && Session.Content.IsRuntimeReady(r.Id))
        .OrderBy(r => r.Id.Value, StringComparer.Ordinal)
        .ToList();

    /// <summary>Why an actor couldn't work a recipe now, or null if they could.</summary>
    public string? ProcessRefusal(Actor actor, RecipeDefinition recipe)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(recipe);
        if (!HasHands(actor))
            return "it can't do that";
        if (recipe.Handler != TransformHandler || !Session.Content.IsRuntimeReady(recipe.Id))
            return $"you don't know how to {recipe.Name.ToLowerInvariant()} yet";
        if (recipe.Station != HandStation || recipe.Heat != "none" || recipe.Power != "none")
            return "that's worked at a station, not in your hands";
        if (ToolsRefusal(actor, recipe.Tools) is { } tools)
            return tools;
        foreach (ItemQuantity input in recipe.Inputs)
            if (actor.Inventory.Count(input.Item) < input.Quantity)
                return $"you need {Quantity(input.Item, input.Quantity)}";
        if (RecipeWaterRefusal(actor, recipe) is { } water)
            return water;
        return null;
    }

    /// <summary>How long a recipe takes this actor, in ticks: its time, slowed by hands that aren't working well.</summary>
    public long ProcessTicks(Actor actor, RecipeDefinition recipe) =>
        Math.Max(1, Math.Max(1, recipe.DurationTicks) * NeedEffectsOf(actor).HandsPercent / 100);

    /// <summary>"a knife", "3 coconut husks": so many of an item kind, as a sentence says it.</summary>
    public string Quantity(ContentId kind, int count)
    {
        ItemDef? def = Catalog.Find(kind);
        if (def is null)
            return $"{count} × {kind.Local}";
        return count == 1 ? def.WithArticle : $"{count} {def.Plural}";
    }

    /// <summary>Works a hand recipe: uses up its inputs, makes its outputs and byproducts. Nothing changes if it's refused.</summary>
    private int Process(Actor actor, ContentId recipeId)
    {
        if (!Session.Content.TryGet(recipeId, out RecipeDefinition? recipe) || recipe is null)
            return Refuse(actor, "there's no such recipe");
        if (ProcessRefusal(actor, recipe) is { } why)
            return Refuse(actor, why);
        // the tools are tried first: worn ones may fail or break (P5c), and then nothing is used up
        var tools = new List<Item>();
        foreach (ItemQuantity tool in recipe.Tools)
        {
            if (UsableTool(actor, tool.Item) is not { } gear)
                continue;
            if (GearRefusal(actor, gear) is { } failed)
                return Refuse(actor, failed);
            tools.Add(gear);
        }

        foreach (ItemQuantity input in recipe.Inputs)
            for (int k = 0; k < input.Quantity; k++)
                actor.Inventory.Use(input.Item);
        if (recipe.SafeWaterMl > 0)
            DrawWater(actor, recipe); // step 2.3: a hand recipe uses its water too, all at once

        var made = new List<GatheredYield>();
        foreach (ItemQuantity line in recipe.Outputs.Concat(recipe.Byproducts))
            made.Add(new GatheredYield(line.Item, line.Quantity));
        bool dropped = false;
        foreach (GatheredYield got in made)
        {
            foreach (Item item in MakeYield(got))
            {
                if (!GiveItem(actor, item))
                {
                    PlaceItem(item, actor.Position, actor.OnDeck);
                    dropped = true;
                }
            }
        }
        foreach (Item gear in tools)
            WearGear(actor, gear, ConditionRules.ActionOf(gear.Kind));
        actor.LastMovedTick = CurrentTick;
        Emit(new RecipeMadePayload(actor, recipe, made, dropped));
        return (int)Math.Min(int.MaxValue, ProcessTicks(actor, recipe));
    }
}
