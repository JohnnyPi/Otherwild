using Otherwild.Content;

namespace Otherwild.Sim.ContentIntegration;

/// <summary>
/// The default pack's items that code names: what a loadout carries, what a loot table or a recipe makes, what the
/// tests set up (P2b). They are only names for content IDs (the 91 kinds the code had before content). Mechanics
/// never check for one of these: they check for a handler (<see cref="ItemHandlers"/>), so that any item with the
/// handler works. A test checks each one is an item in content/packs.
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
    public static readonly ContentId HardCase = new("otherwild:hard-case");

    // step 20a: containers that belong to the room
    public static readonly ContentId Locker = new("otherwild:locker");
    public static readonly ContentId Crate = new("otherwild:crate");
    public static readonly ContentId Desk = new("otherwild:desk");
    public static readonly ContentId Fridge = new("otherwild:fridge");
    public static readonly ContentId Cabinet = new("otherwild:cabinet");
    public static readonly ContentId MedicineCabinet = new("otherwild:medicine-cabinet");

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
    public static readonly ContentId Mre = new("otherwild:mre");
    public static readonly ContentId Crackers = new("otherwild:crackers");
    public static readonly ContentId Jerky = new("otherwild:jerky");
    public static readonly ContentId DriedFruit = new("otherwild:dried-fruit");
    public static readonly ContentId Chocolate = new("otherwild:chocolate");
    public static readonly ContentId Noodles = new("otherwild:noodles");
    public static readonly ContentId CannedPeaches = new("otherwild:canned-peaches");
    public static readonly ContentId Coconut = new("otherwild:coconut");

    // drink
    public static readonly ContentId Canteen = new("otherwild:canteen");
    public static readonly ContentId Soda = new("otherwild:soda");
    public static readonly ContentId Thermos = new("otherwild:thermos");
    public static readonly ContentId WaterTablets = new("otherwild:water-tablets");

    // medicine
    public static readonly ContentId Antiseptic = new("otherwild:antiseptic");
    public static readonly ContentId Splint = new("otherwild:splint");
    public static readonly ContentId SutureKit = new("otherwild:suture-kit");
    public static readonly ContentId Tourniquet = new("otherwild:tourniquet");
    public static readonly ContentId BurnGel = new("otherwild:burn-gel");
    public static readonly ContentId Antibiotics = new("otherwild:antibiotics");
    public static readonly ContentId EpiPen = new("otherwild:epi-pen");

    // lights and power
    public static readonly ContentId Headlamp = new("otherwild:headlamp");
    public static readonly ContentId Lantern = new("otherwild:lantern");
    public static readonly ContentId GlowStick = new("otherwild:glow-stick");
    public static readonly ContentId BatteryAA = new("otherwild:battery-aa");
    public static readonly ContentId Matches = new("otherwild:matches");
    public static readonly ContentId Lighter = new("otherwild:lighter");

    // tools
    public static readonly ContentId Multitool = new("otherwild:multitool");
    public static readonly ContentId BoltCutters = new("otherwild:bolt-cutters");
    public static readonly ContentId WireCutters = new("otherwild:wire-cutters");
    public static readonly ContentId ToolKit = new("otherwild:tool-kit");
    public static readonly ContentId DuctTape = new("otherwild:duct-tape");
    public static readonly ContentId Binoculars = new("otherwild:binoculars");
    public static readonly ContentId Compass = new("otherwild:compass");
    public static readonly ContentId Radio = new("otherwild:radio");
    public static readonly ContentId JerryCan = new("otherwild:jerry-can");
    public static readonly ContentId FireExtinguisher = new("otherwild:fire-extinguisher");
    public static readonly ContentId SpareParts = new("otherwild:spare-parts");

    // guns and ammunition (carried and loaded; firing comes with combat)
    public static readonly ContentId Pistol = new("otherwild:pistol");
    public static readonly ContentId Magazine9mm = new("otherwild:magazine-9mm");
    public static readonly ContentId Rounds9mm = new("otherwild:rounds-9mm");
    public static readonly ContentId Shotgun = new("otherwild:shotgun");
    public static readonly ContentId Shells12 = new("otherwild:shells-12");
    public static readonly ContentId Rifle = new("otherwild:rifle");
    public static readonly ContentId Rounds308 = new("otherwild:rounds-308");
    public static readonly ContentId TranqRifle = new("otherwild:tranq-rifle");
    public static readonly ContentId TranqDart = new("otherwild:tranq-dart");
    public static readonly ContentId FlareGun = new("otherwild:flare-gun");
    public static readonly ContentId FlareShell = new("otherwild:flare-shell");
    public static readonly ContentId Machete = new("otherwild:machete");
    public static readonly ContentId Taser = new("otherwild:taser");

    // clothing
    public static readonly ContentId Poncho = new("otherwild:poncho");
    public static readonly ContentId HardHat = new("otherwild:hard-hat");
    public static readonly ContentId WorkGloves = new("otherwild:work-gloves");
    public static readonly ContentId Boots = new("otherwild:boots");
    public static readonly ContentId TacticalVest = new("otherwild:tactical-vest");
    public static readonly ContentId NightVision = new("otherwild:night-vision");

    // documents and keys
    public static readonly ContentId SecurityLog = new("otherwild:security-log");
    public static readonly ContentId ResearchFile = new("otherwild:research-file");
    public static readonly ContentId DataDrive = new("otherwild:data-drive");
    public static readonly ContentId ParkMap = new("otherwild:park-map");
    public static readonly ContentId Keycard = new("otherwild:keycard");
    public static readonly ContentId Key = new("otherwild:key");

    // parts and makings
    public static readonly ContentId Fuse = new("otherwild:fuse");
    public static readonly ContentId WireSpool = new("otherwild:wire-spool");
    public static readonly ContentId ScrapMetal = new("otherwild:scrap-metal");
    public static readonly ContentId CircuitBoard = new("otherwild:circuit-board");
    public static readonly ContentId Stick = new("otherwild:stick");
    public static readonly ContentId Rag = new("otherwild:rag");
    public static readonly ContentId Torch = new("otherwild:torch");
}
