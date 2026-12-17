using Otherwild.Content;

namespace Otherwild.Sim.ContentIntegration;

/// <summary>
/// The default pack's items that code names: what a loadout carries, what a loot table or a recipe makes, what the
/// tests set up (P2b). They are only names for content IDs: of the 91 kinds the code had before content, the 51 that
/// code or a test still names (step 2.5 dropped the rest). Mechanics never check for one of these: they check for a
/// handler (<see cref="ItemHandlers"/>), so that any item with the handler works. A test checks each one is an item in
/// content/packs.
/// </summary>
public static class OtherwildItems
{
    public static readonly ContentId FirstAidKit = new("otherwild:first-aid-kit");
    public static readonly ContentId Flare = new("otherwild:flare");
    public static readonly ContentId Flashlight = new("otherwild:flashlight");

    /// <summary>Rope and harness, 20 m. Used up by a rappel: it stays tied at the top.</summary>
    public static readonly ContentId Rope = new("otherwild:rope");

    // step 20a: containers you carry
    public static readonly ContentId Daypack = new("otherwild:daypack");
    public static readonly ContentId FieldPack = new("otherwild:field-pack");
    public static readonly ContentId BeltPouch = new("otherwild:belt-pouch");

    // step 20a: containers that belong to the room
    public static readonly ContentId Locker = new("otherwild:locker");
    public static readonly ContentId Crate = new("otherwild:crate");
    public static readonly ContentId Fridge = new("otherwild:fridge");

    // step 20a: a first few of each kind of thing
    public static readonly ContentId WaterBottle = new("otherwild:water-bottle");
    public static readonly ContentId EnergyBar = new("otherwild:energy-bar");
    public static readonly ContentId CannedFood = new("otherwild:canned-food");
    public static readonly ContentId Bandage = new("otherwild:bandage");
    public static readonly ContentId Painkillers = new("otherwild:painkillers");
    public static readonly ContentId Knife = new("otherwild:knife");
    public static readonly ContentId Crowbar = new("otherwild:crowbar");
    public static readonly ContentId BatteryD = new("otherwild:battery-d");
    public static readonly ContentId Notebook = new("otherwild:notebook");

    // step 20b: food
    public static readonly ContentId Coconut = new("otherwild:coconut");

    // drink
    public static readonly ContentId Canteen = new("otherwild:canteen");
    public static readonly ContentId Thermos = new("otherwild:thermos");
    public static readonly ContentId WaterTablets = new("otherwild:water-tablets");

    // medicine
    public static readonly ContentId Antiseptic = new("otherwild:antiseptic");
    public static readonly ContentId Splint = new("otherwild:splint");
    public static readonly ContentId Antibiotics = new("otherwild:antibiotics");
    public static readonly ContentId EpiPen = new("otherwild:epi-pen");

    // lights and power
    public static readonly ContentId Headlamp = new("otherwild:headlamp");
    public static readonly ContentId Lantern = new("otherwild:lantern");
    public static readonly ContentId GlowStick = new("otherwild:glow-stick");
    public static readonly ContentId Matches = new("otherwild:matches");
    public static readonly ContentId Lighter = new("otherwild:lighter");

    // tools
    public static readonly ContentId Multitool = new("otherwild:multitool");
    public static readonly ContentId DuctTape = new("otherwild:duct-tape");
    public static readonly ContentId Compass = new("otherwild:compass");
    public static readonly ContentId Radio = new("otherwild:radio");
    public static readonly ContentId JerryCan = new("otherwild:jerry-can");
    public static readonly ContentId FireExtinguisher = new("otherwild:fire-extinguisher");
    public static readonly ContentId SpareParts = new("otherwild:spare-parts");

    // guns and ammunition (carried and loaded; firing comes with combat)
    public static readonly ContentId Pistol = new("otherwild:pistol");
    public static readonly ContentId Magazine9mm = new("otherwild:magazine-9mm");
    public static readonly ContentId Rounds9mm = new("otherwild:rounds-9mm");
    public static readonly ContentId Rifle = new("otherwild:rifle");
    public static readonly ContentId Machete = new("otherwild:machete");

    // clothing
    public static readonly ContentId Poncho = new("otherwild:poncho");

    // documents and keys
    public static readonly ContentId ParkMap = new("otherwild:park-map");
    public static readonly ContentId Keycard = new("otherwild:keycard");

    // parts and makings
    public static readonly ContentId CircuitBoard = new("otherwild:circuit-board");
    public static readonly ContentId Stick = new("otherwild:stick");
    public static readonly ContentId Rag = new("otherwild:rag");
    public static readonly ContentId Torch = new("otherwild:torch");
}
