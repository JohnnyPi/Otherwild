using Otherwild.Content;

namespace Otherwild.Sim.ContentIntegration;

/// <summary>
/// The item mechanics the sim has, as handler keys that item definitions name (P2a). Since P2b the code checks for
/// the key, never for a particular item (<c>ItemDef.Has</c>, <c>Inventory.HasWith</c>), so any item that names a key
/// gets its mechanic. A <c>use.*</c> key is what using the item on its own does (<c>Recipes.UseOf</c>); the others
/// are the mechanics elsewhere, named where they live.
/// </summary>
public static class ItemHandlers
{
    // Using an item on its own (Recipes.UseOf, Simulation.ItemUse).
    public const string Eat = "use.eat";
    public const string Drink = "use.drink";
    public const string Read = "use.read";
    public const string StopBleeding = "use.stop_bleeding";
    public const string Painkillers = "use.painkillers";
    public const string Antibiotics = "use.antibiotics";
    public const string CleanWounds = "use.clean_wounds";
    public const string DressWounds = "use.dress_wounds";
    public const string Adrenaline = "use.adrenaline";
    public const string SwitchLight = "use.switch_light";
    public const string Crack = "use.crack";
    public const string LightTorch = "use.light_torch";
    public const string Bearing = "use.bearing";
    public const string Listen = "use.listen";
    public const string TreatWater = "use.treat_water";

    // Kind-specific mechanics elsewhere.
    public const string FirstAid = "treat.first_aid";
    public const string Flare = "light.flare";
    public const string GlowStick = "light.glow_stick";
    public const string Flashlight = "light.flashlight";
    public const string Headlamp = "light.headlamp";
    public const string Lantern = "light.lantern";
    public const string Torch = "light.torch";
    public const string Flame = "fire.flame";
    public const string Extinguish = "fire.extinguish";
    public const string JerryCan = "fuel.jerry_can";
    public const string Rope = "climb.rope";
    public const string Pry = "tool.pry";
    public const string ToolKit = "repair.tool_kit";
    public const string SpareParts = "repair.spare_parts";
    public const string Keycard = "key.keycard";
    public const string ParkMap = "map.park_map";
    public const string Refill = "water.refill";
    public const string RainCover = "wear.rain_cover";

    /// <summary>The use handlers, one per <see cref="Actors.ItemUse"/> way of using (two for taking medicine, two for wounds).</summary>
    public static IReadOnlyList<string> UseKeys { get; } = Array.AsReadOnly(new[]
    {
        Eat, Drink, Read, StopBleeding, Painkillers, Antibiotics, CleanWounds, DressWounds, Adrenaline, SwitchLight, Crack,
        LightTorch, Bearing, Listen, TreatWater,
    });

    /// <summary>
    /// The contracts, each with its <see cref="HandlerContract.Check"/> (step 2.2): what an item must have for its mechanic to
    /// work. A load whose item misses it fails with an error naming the item, the handler and the field. Every handler also
    /// checks that the item can be carried (not <c>size: fixed</c>), and every <c>use.*</c> handler that it's the item's only
    /// one (<see cref="Actors.Recipes.UseOf"/> takes the first). Six need nothing more: use.bearing, use.treat_water, climb.rope,
    /// tool.pry, repair.tool_kit and repair.spare_parts.
    /// </summary>
    public static IReadOnlyList<HandlerContract> Contracts { get; } = Array.AsReadOnly(new[]
    {
        Item(Eat, "Eaten, one at a time: its food values feed hunger and thirst (Simulation.ItemUse, Nutrition.Food).",
            d => d.Food is null ? $"{Eat} needs food (kcal, water_ml, alert_minutes): eating it would give nothing." : null),
        Item(Drink, "Drunk a dose at a time from its fill; unsafe water risks a gut infection (Nutrition.Drink).",
            d => FillIn(Drink, d, "ml", "each drink is measured out of it, a dose at a time")
                ?? Category(Drink, d, "potable", "water treatment looks for potable things")),
        Item(Read, "Read: a document's text.",
            d => Category(Read, d, "document", "it's read as a document")),
        Item(StopBleeding, "Stops the bleeding of one bleeding wound.", Medical(StopBleeding)),
        Item(Painkillers, "Pills that dull pain for four game hours.",
            d => FillIn(Painkillers, d, null, "each dose is taken out of what it holds") ?? Medical(Painkillers)(d)),
        Item(Antibiotics, "Pills against sickness.",
            d => FillIn(Antibiotics, d, null, "each dose is taken out of what it holds") ?? Medical(Antibiotics)(d)),
        Item(CleanWounds, "Cleans and dresses wounds (antiseptic, stitches, burn gel).", Medical(CleanWounds)),
        Item(DressWounds, "Dresses wounds without cleaning them (a splint).", Medical(DressWounds)),
        Item(Adrenaline, "Pain shut out and full breath for a little while.", Medical(Adrenaline)),
        Item(SwitchLight, "A worn or carried light switched on or off.",
            d => Category(SwitchLight, d, "light", "it's a light") ?? Slots(SwitchLight, d, "it comes on only with every slot filled and charged")),
        Item(Crack, "A glow stick cracked: it glows for eight hours.",
            d => Also(Crack, d, GlowStick, "a cracked stick glows as a glow stick")),
        Item(LightTorch, "Lit from a flame or another torch: it burns half an hour.",
            d => Also(LightTorch, d, Torch, "what's lit burns as a torch")),
        Item(Bearing, "Says which way you face."),
        Item(Listen, "Switched on and listened to: static others can hear.",
            d => Slots(Listen, d, "it plays only with every slot filled and charged")),
        Item(TreatWater, "Makes the water you carry safe."),
        Item(FirstAid, "Treats a wound (its own key, Simulation.TreatWound).", Medical(FirstAid)),
        Item(Flare, "Lit and thrown: burns red where it lands, and can start a fire (Simulation, Simulation.Fire).",
            d => Category(Flare, d, "light", "it's a light")),
        Item(GlowStick, "Thrown, or carried glowing: a dim light, even from a pocket (Simulation.Lights).",
            d => Category(GlowStick, d, "light", "it's a light")),
        Item(Flashlight, "A battery beam you aim; its batteries run down while it's on.",
            d => Category(Flashlight, d, "light", "it's a light") ?? Slots(Flashlight, d, "it comes on only with every slot filled and charged")),
        Item(Headlamp, "A beam where you face, worn; a dim glow when set down.",
            d => Category(Headlamp, d, "light", "it's a light")
                ?? (d.Wear == "head" ? null : $"{Headlamp} needs wear: head: its beam goes where the wearer faces.")
                ?? Also(Headlamp, d, SwitchLight, "that's how it's switched on")),
        Item(Lantern, "A light all round, carried or set down.",
            d => Category(Lantern, d, "light", "it's a light") ?? Also(Lantern, d, SwitchLight, "that's how it's switched on")),
        Item(Torch, "A burning light, and a flame to light things from.",
            d => Category(Torch, d, "light", "it's a light") ?? Also(Torch, d, LightTorch, "that's how it's lit")),
        Item(Flame, "Lights torches and fires (a lighter, matches).",
            d => FillIn(Flame, d, null, "each light takes one from it")),
        Item(Extinguish, "Puts out fire, a charge at a time.",
            d => FillIn(Extinguish, d, null, "each use takes a charge from it")),
        Item(JerryCan, "Pours fuel to burn, or fills a generator's tank.",
            d => FillIn(JerryCan, d, "L", "fuel is poured and measured in litres")),
        Item(Rope, "Ropes you down a drop; it stays tied at the top."),
        Item(Pry, "Forces a lock: slow and loud."),
        Item(ToolKit, "Makes repairs go better and faster."),
        Item(SpareParts, "What a seized generator needs; used up by the repair."),
        Item(Keycard, "Opens doors by its site and level, and the monorail.",
            d => Category(Keycard, d, "key", "locks open only for keys")),
        Item(ParkMap, "Charts its sheet of the island when picked up or read (Simulation.Knowledge).",
            d => Category(ParkMap, d, "document", "it's a document")),
        Item(Refill, "Filled from a stream, river or pool (unsafe until treated).",
            d => FillIn(Refill, d, "ml", "it's filled to its capacity with water")
                ?? Category(Refill, d, "potable", "water treatment looks for potable things")),
        Item(RainCover, "Keeps the rain off when worn on the body.",
            d => d.Wear == "body" ? null : $"{RainCover} needs wear: body: it keeps the rain off only when worn on the body."),
    });

    private static HandlerContract Item(string key, string summary, Func<ItemDefinition, string?>? needs = null) =>
        new(key, ContentKinds.Item, Implemented: true, summary, d => d is ItemDefinition item ? Check(key, item, needs) : null);

    /// <summary>What every item handler checks, then the handler's own needs.</summary>
    private static string? Check(string key, ItemDefinition d, Func<ItemDefinition, string?>? needs)
    {
        if (d.Size == "fixed")
            return $"{key} works on an item you carry, but size: fixed can't be picked up.";
        if (key.StartsWith("use.", StringComparison.Ordinal) && d.Handlers.FirstOrDefault(h => UseKeys.Contains(h)) is { } first && first != key)
            return $"{key} is a second use handler after {first} (handlers): an item is used one way, so only {first} would ever run.";
        return needs?.Invoke(d);
    }

    private static string? Category(string key, ItemDefinition d, string category, string why) =>
        d.Is(category) ? null : $"{key} needs the {category} category (categories): {why}.";

    private static Func<ItemDefinition, string?> Medical(string key) =>
        d => Category(key, d, "medical", "it's medical supplies");

    /// <summary>A fill, in this unit when one is given.</summary>
    private static string? FillIn(string key, ItemDefinition d, string? unit, string why)
    {
        if (d.Fill is not { } fill)
            return $"{key} needs fill{(unit is null ? "" : $" (unit: {unit})")}: {why}.";
        if (unit is not null && fill.Unit != unit)
            return $"{key} needs fill in {unit}, not {fill.Unit} (fill.unit): {why}.";
        return null;
    }

    /// <summary>Battery slots: <c>holds</c> with <c>only</c> and <c>max_items</c>, what <c>Item.Charged</c> reads.</summary>
    private static string? Slots(string key, ItemDefinition d, string why) =>
        d.Holds is { Only.Count: > 0, MaxItems: < int.MaxValue }
            ? null
            : $"{key} needs holds with only and max_items (its battery slots): {why}.";

    private static string? Also(string key, ItemDefinition d, string other, string why) =>
        d.Handlers.Contains(other) ? null : $"{key} needs {other} too (handlers): {why}.";
}
