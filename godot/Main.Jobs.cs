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
/// Station jobs in the menu, the tooltip and the log (P5b-2): right-click a fire pit beside you to cook or boil over
/// its fire, or anywhere in the coastal service yard's workshop floor or electrical bench while you're in it to work
/// there. A running job can be stopped (everything comes back); a finished one is taken from the same menu. The map
/// draws a pot on a pit with a job (<see cref="Rendering.AsciiMapView"/>).
/// </summary>
public partial class Main
{
    private void SubscribeToJobEvents()
    {
        _sim.JobStarted += OnJobStarted;
        _sim.JobCompleted += OnJobCompleted;
        _sim.JobCollected += OnJobCollected;
        _sim.JobCancelled += OnJobCancelled;
        _sim.GearFailed += OnGearFailed;
        _sim.GearBroke += OnGearBroke;
        _sim.GearWorn += OnGearWorn;
        _sim.ItemRepaired += OnItemRepaired;
    }

    private void OnGearFailed(Actor actor, Item item)
    {
        if (actor == _playerActor)
            Say($"Your {item.Def.Name} fails. It may work if you try again.");
    }

    private void OnGearBroke(Actor? actor, Item item)
    {
        if (actor == _playerActor || actor is null && _playerActor.Inventory.Find(item.Id) is not null)
            Say($"Your {item.Def.Name} breaks. It won't work until it's repaired.");
    }

    private void OnGearWorn(Actor? actor, Item item, ConditionBand band)
    {
        if (actor == _playerActor || actor is null && _playerActor.Inventory.Find(item.Id) is not null)
            Say($"Your {item.Def.Name} is {ConditionRules.Word(band)} now.");
    }

    private void OnItemRepaired(StationJob job, Item item, ConditionBand from)
    {
        if (job.WorkerId == _playerActor.Id)
            Say($"The {item.Def.Name} is repaired, {ConditionRules.Word(from)} to {ConditionRules.Word(item.Band)}: it's waiting for you to take it.");
    }

    private void OnJobStarted(Actor actor, StationJob job)
    {
        if (actor != _playerActor)
            return;
        string what = job.Boiling is { } water ? $"You set the water in the {water.Def.Name} to boil" : $"You start: {job.Recipe.Name}";
        Say($"{what}. About {Duration(job.NeedTicks)}" + (job.NeedsHeat ? ", while the fire burns." : "."));
    }

    private void OnJobCompleted(StationJob job)
    {
        if (job.WorkerId != _playerActor.Id || job.Repairing is not null) // a repair says so itself
            return;
        Say(job.Boiling is { } water
            ? $"The water in the {water.Def.Name} has boiled: it's safe to drink, waiting by the fire."
            : $"{job.Recipe.Name} is done: it's waiting for you to take it.");
    }

    private void OnJobCollected(Actor actor, StationJob job, IReadOnlyList<GatheredYield> made, bool dropped)
    {
        if (actor != _playerActor)
            return;
        string got = job.Boiling is { } water ? $"the {water.Def.Name} of boiled water"
            : job.Repairing is { } gear ? $"the {gear.Describe()}"
            : string.Join(", ", made.Select(YieldText));
        Say($"You take {got}." + (dropped ? " Your hands are full: some of it is at your feet." : ""));
    }

    private void OnJobCancelled(Actor actor, StationJob job, bool dropped)
    {
        if (actor != _playerActor)
            return;
        Say($"You stop: {job.Recipe.Name}, and take everything back." + (dropped ? " Your hands are full: some of it is at your feet." : ""));
    }

    /// <summary>
    /// The menu's job entries for a station on this tile you can work at: a fire pit beside you, or the bench room you're
    /// in. With a job there, stop it or take what it made; without, each recipe worked there, and why not if you can't.
    /// </summary>
    private void AddJobChoices(List<MenuChoice> choices, TilePos tile)
    {
        foreach (StationPlace place in _sim.StationsWithinReach(_playerActor))
        {
            bool here = place.Pit is { } pit ? _sim.TileOf(pit) == tile : place.Room is { } room && _sim.RoomAt(tile)?.Id == room.Id;
            if (!here)
                continue;
            string station = place.Key;
            if (_sim.JobAt(station) is { } job)
            {
                if (job.Done)
                    choices.Add(new MenuChoice($"Take what's ready ({job.Recipe.Name})", () => Submit(new CollectJobAction(station)),
                        job.Boiling is { } water ? $"the {water.Def.Name}, boiled"
                        : job.Repairing is { } gear ? gear.Describe()
                        : string.Join(", ", job.Output.Select(i => i.Describe()))));
                else
                    choices.Add(new MenuChoice($"Stop: {job.Recipe.Name}", () => Submit(new CancelJobAction(station)),
                        $"{job.Percent}% done; everything comes back"));
                continue;
            }
            foreach (RecipeDefinition recipe in _sim.RecipesAt(place.Kind))
            {
                ContentId id = recipe.Id;
                if (recipe.Handler == Simulation.BoilHandler)
                {
                    AddBoilChoices(choices, recipe, station);
                    continue;
                }
                if (recipe.Handler == Simulation.RepairHandler)
                {
                    AddRepairChoices(choices, recipe, station);
                    continue;
                }
                string? why = _sim.JobRefusal(_playerActor, recipe, station);
                string makes = string.Join(", ", recipe.Outputs.Select(o => _sim.Quantity(o.Item, o.Quantity)));
                string hint = why ?? $"about {Duration(_sim.ProcessTicks(_playerActor, recipe))}" + (recipe.Heat != "none" ? " over the fire" : "");
                choices.Add(new MenuChoice($"{recipe.Name} ({makes})", () => Submit(new StartJobAction(id, station)), hint, why is null));
            }
        }
    }

    /// <summary>A boiling entry for each carried container of untreated water, or one saying why you can't boil any.</summary>
    private void AddBoilChoices(List<MenuChoice> choices, RecipeDefinition recipe, string station)
    {
        ContentId id = recipe.Id;
        var waters = _playerActor.Inventory.All.Where(i => Simulation.WaterToBoil(_playerActor, i.Id) == i).ToList();
        foreach (Item water in waters)
        {
            int itemId = water.Id;
            string? why = _sim.JobRefusal(_playerActor, recipe, station, itemId);
            choices.Add(new MenuChoice($"Boil the water in the {water.Def.Name}", () => Submit(new StartJobAction(id, station, itemId)),
                why ?? $"about {Duration(_sim.ProcessTicks(_playerActor, recipe))} over the fire: then it's safe to drink", why is null));
        }
        if (waters.Count == 0)
            choices.Add(new MenuChoice(recipe.Name, () => { }, _sim.JobRefusal(_playerActor, recipe, station), false));
    }

    /// <summary>A repair entry for each carried item the recipe repairs that needs it, or one saying why not.</summary>
    private void AddRepairChoices(List<MenuChoice> choices, RecipeDefinition recipe, string station)
    {
        ContentId id = recipe.Id;
        var gear = _playerActor.Inventory.All.Where(i => Simulation.GearToRepair(_playerActor, recipe, i.Id) == i).ToList();
        foreach (Item item in gear)
        {
            int itemId = item.Id;
            string? why = _sim.JobRefusal(_playerActor, recipe, station, itemId);
            int percent = ConditionRules.RepairTimePercent(item.Condition, item.Broken);
            long ticks = _sim.ProcessTicks(_playerActor, recipe) * percent / 100;
            string to = ConditionRules.Word(ConditionRules.BandOf(ConditionRules.RepairTo(item.Condition, item.Broken) ?? 100, false));
            choices.Add(new MenuChoice($"{recipe.Name}: the {item.Describe()}", () => Submit(new StartJobAction(id, station, itemId)),
                why ?? $"about {Duration(ticks)}: up to {to}", why is null));
        }
        if (gear.Count == 0)
            choices.Add(new MenuChoice(recipe.Name, () => { }, _sim.JobRefusal(_playerActor, recipe, station), false));
    }

    /// <summary>What the tooltip and "Look" say about a station on this tile: the job there, or what a bench is for.</summary>
    private void AddJobFacts(List<(string Text, Color? Color)> facts, TilePos tile)
    {
        string? station = null;
        if (_sim.PitAt(tile) is { } pit)
            station = Simulation.PitStation(pit);
        else if (_sim.RoomAt(tile) is { } room && StationRules.BenchIn(room) is { } bench)
        {
            station = Simulation.RoomStation(room);
            if (_sim.JobAt(station) is null)
                facts.Add(($"A bench to work at: {string.Join(", ", _sim.RecipesAt(bench).Select(r => r.Name))}", HudTheme.Muted));
        }
        if (station is null || _sim.JobAt(station) is not { } job)
            return;
        if (job.Done)
            facts.Add(($"{job.Recipe.Name}: ready to take", HudTheme.Amber));
        else if (job.NeedsHeat && _sim.FireAt(tile) is null)
            facts.Add(($"{job.Recipe.Name}: {job.Percent}%, waiting for the fire", HudTheme.Muted));
        else
            facts.Add(($"{job.Recipe.Name}: {job.Percent}%, about {Duration(job.TicksLeft)} left", HudTheme.Ink));
    }
}
