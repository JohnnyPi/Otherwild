#nullable enable
using System.Collections.Generic;
using System.Linq;
using Godot;
using Otherwild.Content;
using Otherwild.Game.Ui;
using Otherwild.Sim;
using Otherwild.Sim.Actors;
using Otherwild.Sim.World;

namespace Otherwild.Game;

/// <summary>
/// Fire pits and hand recipes in the menu, the tooltip and the log (P5b): dig a pit beside you, lay wood and tinder
/// in it, light it as you'd light anything (Main.Fire's entries), and work hand recipes from an item's menu. The map
/// draws the pits (<see cref="Rendering.AsciiMapView"/>).
/// </summary>
public partial class Main
{
    private void SubscribeToPitEvents()
    {
        _sim.FirePitDug += OnFirePitDug;
        _sim.FirePitFed += OnFirePitFed;
        _sim.RecipeMade += OnRecipeMade;
    }

    private void OnFirePitDug(Actor actor, FirePit pit)
    {
        if (actor == _playerActor)
            Say("You scrape out a fire pit and ring it with stones.");
    }

    private void OnFirePitFed(Actor actor, FirePit pit, ContentId fuel, bool burning)
    {
        if (actor != _playerActor)
            return;
        string what = _sim.Catalog.Find(fuel)?.WithArticle ?? "it";
        Say(burning ? $"You put {what} on the fire." : $"You lay {what} in the pit.", quiet: true);
    }

    private void OnRecipeMade(Actor actor, RecipeDefinition recipe, IReadOnlyList<GatheredYield> made, bool dropped)
    {
        if (actor != _playerActor)
            return;
        string got = string.Join(", ", made.Select(YieldText));
        Say($"{recipe.Name}: {got}." + (dropped ? " Your hands are full: some of it is at your feet." : ""));
    }

    /// <summary>The menu's pit entries, on your tile or beside it: dig one, or lay each kind of fuel you carry in it.</summary>
    private void AddPitChoices(List<MenuChoice> choices, TilePos tile, int reach)
    {
        if (reach > 1)
            return;
        Direction? way = reach == 0 ? null : Directions.FromDelta(tile.X - _playerActor.Position.X, tile.Y - _playerActor.Position.Y);
        if (_sim.PitAt(tile) is null)
        {
            // only where a pit could go: the menu isn't the place to explain why not on a wall
            if (_sim.DigRefusal(_playerActor, tile) is null)
                choices.Add(new MenuChoice(reach == 0 ? "Dig a fire pit here" : "Dig a fire pit there", () => Submit(new DigPitAction(way)),
                    $"about {Duration(_sim.DigTicks(_playerActor, tile))}: a fire in it can't spread"));
            return;
        }
        bool burning = _sim.FireAt(tile) is not null;
        var fuels = _playerActor.Inventory.All
            .Where(i => PitRules.FuelOf(i.Kind) is not null && (!i.Def.Stacks || i.Amount > 0))
            .GroupBy(i => i.Kind)
            .Select(g => g.First())
            .OrderByDescending(i => PitRules.FuelOf(i.Kind)!.Value.Steps)
            .ThenBy(i => i.Kind.Value);
        foreach (Item item in fuels)
        {
            var (steps, tinder) = PitRules.FuelOf(item.Kind)!.Value;
            string? why = _sim.FeedRefusal(_playerActor, item, tile);
            string what = item.Def.WithArticle.ToLowerInvariant();
            string hint = why ?? (tinder && !burning ? "tinder: a match or a lighter will catch it" : $"+{Duration(steps * (long)FireRules.StepTicks)} of fire");
            int id = item.Id;
            choices.Add(new MenuChoice(burning ? $"Put {what} on the fire" : $"Lay {what} in the pit",
                () => Submit(new FeedPitAction(id, way)), hint, why is null));
        }
    }

    /// <summary>What the tooltip and "Look" say about a pit on this tile.</summary>
    private void AddPitFacts(List<(string Text, Color? Color)> facts, TilePos tile)
    {
        if (_sim.PitAt(tile) is not { } pit)
            return;
        int fuel = _sim.FuelIn(pit);
        string left = Duration(fuel * (long)FireRules.StepTicks);
        if (_sim.FireAt(tile) is not null)
            facts.Add((fuel > 0 ? $"Fire pit, burning: about {left} of wood left" : "Fire pit, burning low: feed it or it goes out", HudTheme.Amber));
        else if (fuel > 0)
            facts.Add(($"Fire pit, cold: about {left} of wood laid{(pit.Tinder ? ", tinder under it" : ", no tinder")}", HudTheme.Muted));
        else
            facts.Add(("Fire pit, cold and empty: lay wood and tinder in it", HudTheme.Muted));
    }

    /// <summary>The hand recipes this carried item goes into, as menu entries: what they make, and why not if they can't.</summary>
    private void AddRecipeChoices(List<MenuChoice> choices, Item item)
    {
        foreach (RecipeDefinition recipe in _sim.HandRecipes)
        {
            if (!recipe.Inputs.Any(i => i.Item == item.Kind))
                continue;
            string? why = _sim.ProcessRefusal(_playerActor, recipe);
            ContentId id = recipe.Id;
            string makes = string.Join(", ", recipe.Outputs.Select(o => _sim.Quantity(o.Item, o.Quantity)));
            choices.Add(new MenuChoice($"{recipe.Name} ({makes})", () => Submit(new ProcessAction(id)),
                why ?? $"about {Duration(_sim.ProcessTicks(_playerActor, recipe))}", why is null));
        }
    }
}
