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
/// Resource sources in the log, the tooltip and the menu (P5a): palms, driftwood, vines, greens and reef fish outdoors,
/// dead electronics and old cargo in the rooms. The map draws them (<see cref="Rendering.AsciiMapView"/>); here a
/// survivor beside one can gather from it, and is told what they got.
/// </summary>
public partial class Main
{
    private void SubscribeToSourceEvents()
    {
        _sim.ResourceGathered += OnResourceGathered;
    }

    private void OnResourceGathered(Actor actor, SourceInstance source, IReadOnlyList<GatheredYield> harvest, bool dropped)
    {
        if (actor != _playerActor)
        {
            if (Shown(actor))
                Say($"{actor.Name} gathers from the {source.Called}.", quiet: true);
            return;
        }
        string got = string.Join(", ", harvest.Select(YieldText));
        string left = source.Batches > 0 ? ""
            : source.Finite ? " There's nothing more worth taking."
            : " That's all it has for now.";
        Say($"From the {source.Called}: {got}.{left}" + (dropped ? " Your hands are full: some of it is at your feet." : ""));
    }

    private string YieldText(GatheredYield y)
    {
        ItemDef? def = _sim.Catalog.Find(y.Kind);
        if (def is null)
            return $"{y.Count} × {y.Kind.Local}";
        return y.Count == 1 ? def.WithArticle : $"{y.Count} {def.Plural}";
    }

    /// <summary>The menu entry for gathering from a source on this tile, if there's one and it's within reach.</summary>
    private void AddSourceChoices(List<MenuChoice> choices, TilePos tile, int reach)
    {
        if (reach > 1 || _sim.SourceAt(tile) is not { } source)
            return;
        string? why = _sim.GatherRefusal(_playerActor, source);
        int index = source.Index;
        choices.Add(new MenuChoice($"Gather from the {source.Called}", () => Submit(new GatherAction(index)),
            why ?? $"about {Duration(_sim.GatherTicks(_playerActor, source))}, {BatchesText(source)}", why is null));
    }

    /// <summary>What the tooltip and "Look" say about a source on this tile.</summary>
    private void AddSourceFacts(List<(string Text, Color? Color)> facts, TilePos tile)
    {
        if (_sim.SourceAt(tile) is not { } source)
            return;
        facts.Add(($"{source.Name}: {BatchesText(source)}", source.Batches > 0 ? HudTheme.Safe : HudTheme.Muted));
        if (source.Kind.RequiredTool is { } tool)
            facts.Add(($"Needs {(_sim.Catalog.Find(tool)?.WithArticle ?? tool.Local)}",
                _playerActor.Inventory.Has(tool) ? HudTheme.Muted : HudTheme.Caution));
        if (source.Kind.Description.Length > 0)
            facts.Add((source.Kind.Description, HudTheme.Muted));
    }

    /// <summary>A short length of game time: "45 s", "4 min".</summary>
    private static string Duration(long ticks)
    {
        long seconds = (ticks + ContentTime.TicksPerActionSecond / 2) / ContentTime.TicksPerActionSecond;
        return seconds < 90 ? $"{seconds} s" : $"{(seconds + 30) / 60} min";
    }

    private static string BatchesText(SourceInstance source) =>
        source.Batches > 0 ? $"{source.Batches} of {source.Kind.MaxBatches} harvests left"
        : source.Finite ? "nothing left"
        : source.StormDriven ? "picked clean: a storm will wash more up"
        : "picked clean for now: it grows back";
}
