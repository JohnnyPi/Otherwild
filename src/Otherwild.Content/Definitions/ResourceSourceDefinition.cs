#nullable enable
namespace Otherwild.Content;

/// <summary>
/// <c>kind: resource_source</c>. A type of gatherable place (<c>SRC-005</c> Vine Thicket). Each placed one is an
/// instance with its own stock; regrowth is a world event, never a refill on reload.
/// </summary>
public sealed record ResourceSourceDefinition : ContentDefinition
{
    public override string Kind => ContentKinds.ResourceSource;

    public string Handler => Handlers.Count > 0 ? Handlers[0] : "";

    /// <summary>The tool a harvest needs, if any.</summary>
    public ContentId? RequiredTool { get; init; }

    /// <summary><c>finite</c> or <c>world_event</c>.</summary>
    public string RenewalMode { get; init; } = "finite";

    /// <summary>The world event that renews it, for <c>world_event</c> renewal.</summary>
    public string? RenewalEvent { get; init; }

    /// <summary>Harvests before it's empty (and, when renewable, before it needs its event).</summary>
    public int MaxBatches { get; init; } = 1;

    /// <summary>
    /// How long one harvest takes, in sim ticks, from <c>duration_action_seconds</c> or <c>duration_game_minutes</c>
    /// (P5a). 0 when the source doesn't say, and the sim's default applies.
    /// </summary>
    public long DurationTicks { get; init; }

    /// <summary>
    /// For <c>world_event</c> renewal: game hours between the events that each give back one batch (P5a). For an
    /// <c>ecology.*</c> event they're hours on the world clock; for a <c>weather.*</c> event, hours of storm at the
    /// source. 0 when the source doesn't say: nothing in the sim raises its event yet.
    /// </summary>
    public int RenewEveryGameHours { get; init; }

    public IReadOnlyList<YieldRange> Yields { get; init; } = [];

    internal override void WriteFields(CanonicalWriter w)
    {
        w.Field("required_tool", RequiredTool);
        w.Field("renewal_mode", RenewalMode);
        w.Text("renewal_event");
        if (RenewalEvent is null)
            w.Nothing();
        else
            w.Text(RenewalEvent);
        w.Field("max_batches", MaxBatches);
        w.Field("duration_ticks", DurationTicks);
        w.Field("renew_every_game_hours", RenewEveryGameHours);
        w.Text("yields");
        w.Count(Yields.Count);
        foreach (YieldRange y in Yields)
        {
            w.Text(y.Item.Value);
            w.Number(y.Min);
            w.Number(y.Max);
        }
    }
}
