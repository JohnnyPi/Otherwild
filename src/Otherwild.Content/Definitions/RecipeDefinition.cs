#nullable enable
namespace Otherwild.Content;

/// <summary>
/// <c>kind: recipe</c>. A process worked at a station: inputs consumed, tools kept, outputs made, or targets
/// changed in place (a repair keeps the same item instance).
/// </summary>
public sealed record RecipeDefinition : ContentDefinition
{
    public override string Kind => ContentKinds.Recipe;

    /// <summary>The recipe's one handler key (<c>process.transform</c>, <c>process.repair</c>).</summary>
    public string Handler => Handlers.Count > 0 ? Handlers[0] : "";

    public required ContentId Station { get; init; }

    /// <summary>In sim ticks, from <c>duration_action_seconds</c> or <c>duration_game_minutes</c>.</summary>
    public long DurationTicks { get; init; }

    public IReadOnlyList<ItemQuantity> Inputs { get; init; } = [];
    public IReadOnlyList<ItemQuantity> Tools { get; init; } = [];
    public IReadOnlyList<ItemQuantity> Outputs { get; init; } = [];
    public IReadOnlyList<ItemQuantity> Byproducts { get; init; } = [];
    public IReadOnlyList<ItemQuantity> Targets { get; init; } = [];

    /// <summary><c>none</c> or <c>available</c>.</summary>
    public string Heat { get; init; } = "none";

    /// <summary><c>none</c> or <c>available</c>.</summary>
    public string Power { get; init; } = "none";

    /// <summary>
    /// Water the recipe uses, ml, from <c>safe_water_ml</c>: drawn at the start from the water the worker carries, of the
    /// kind <see cref="Water"/> says (P5b; step 2.3). 0 for none.
    /// </summary>
    public int SafeWaterMl { get; init; }

    /// <summary>
    /// Which water <see cref="SafeWaterMl"/> takes, from <c>water</c> (step 2.3): <see cref="SafeWater"/>, only water that
    /// isn't untreated, or <see cref="AnyWater"/>, untreated water first, then safe. When not given, any for a recipe that
    /// needs heat (it boils), safe otherwise (<see cref="DefaultWater"/>).
    /// </summary>
    public string Water { get; init; } = SafeWater;

    public const string SafeWater = "safe";
    public const string AnyWater = "any";

    /// <summary>The water a recipe takes when it doesn't say: any over heat, safe otherwise.</summary>
    public static string DefaultWater(string heat) => heat == "none" ? SafeWater : AnyWater;

    /// <summary>Whether it takes untreated water (first) as well as safe.</summary>
    public bool TakesAnyWater => Water == AnyWater;

    internal override void WriteFields(CanonicalWriter w)
    {
        w.Field("station", Station);
        w.Field("duration_ticks", DurationTicks);
        CanonicalLines.Write(w, "inputs", Inputs);
        CanonicalLines.Write(w, "tools", Tools);
        CanonicalLines.Write(w, "outputs", Outputs);
        CanonicalLines.Write(w, "byproducts", Byproducts);
        CanonicalLines.Write(w, "targets", Targets);
        w.Field("heat", Heat);
        w.Field("power", Power);
        w.Field("safe_water_ml", SafeWaterMl);
        // only when it isn't the default for the recipe's heat, so packs that don't say keep their fingerprints
        if (Water != DefaultWater(Heat))
            w.Field("water", Water);
    }
}
