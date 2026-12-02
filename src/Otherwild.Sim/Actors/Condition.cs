using Otherwild.Content;
using Otherwild.Sim.World;

namespace Otherwild.Sim.Actors;

/// <summary>
/// The bands a piece of gear's condition falls in (P5c). Good, worn and damaged go by the number; broken is a state
/// low condition rolls into with use, so a radio may give out at 24 or hold on to 9.
/// </summary>
public enum ConditionBand
{
    /// <summary>75 and up: it works.</summary>
    Good,

    /// <summary>50–74: it works, but shows its use.</summary>
    Worn,

    /// <summary>25–49: now and then a use fails.</summary>
    Damaged,

    /// <summary>Below 25: uses fail more often, and each may break it.</summary>
    Failing,

    /// <summary>It won't work until it's repaired.</summary>
    Broken,
}

/// <summary>
/// What a use does with a piece of gear (P5c): the first axis of the wear table. The second is what the gear is made of
/// (<see cref="ItemCondition.Material"/>), and the third what it works against (a percentage: roots wear a shovel
/// more than sand). A table to grow into a material-against-material system later.
/// </summary>
public enum WearAction
{
    Chop,
    Cut,
    Dig,
    Pry,
    Impact,
    Fasten,
    Solder,
    Measure,
    Cook,
    Spray,
    Shoot,
    Switch,
}

/// <summary>
/// The rules of condition (P5c): bands, how often a use fails or breaks, how fast use wears what, how far a repair lifts
/// it, and how found gear has aged. Every number is a first guess for tuning.
/// </summary>
public static class ConditionRules
{
    /// <summary>A new piece of gear, in tenths of a point.</summary>
    public const int FullTenths = 1000;

    public const int GoodFrom = 75, WornFrom = 50, DamagedFrom = 25;

    /// <summary>From here down, each use may break it.</summary>
    public const int BreaksFrom = 25;

    public static ConditionBand BandOf(int condition, bool broken) =>
        broken ? ConditionBand.Broken
        : condition >= GoodFrom ? ConditionBand.Good
        : condition >= WornFrom ? ConditionBand.Worn
        : condition >= DamagedFrom ? ConditionBand.Damaged
        : ConditionBand.Failing;

    /// <summary>How a description names a band: "worn", "damaged", "failing", "broken" ("good" for good).</summary>
    public static string Word(ConditionBand band) => band switch
    {
        ConditionBand.Worn => "worn",
        ConditionBand.Damaged => "damaged",
        ConditionBand.Failing => "failing",
        ConditionBand.Broken => "broken",
        _ => "good",
    };

    /// <summary>
    /// The chance, percent, that a use fails this once (the light flickers out, the radio cuts to nothing): none while
    /// it's good or worn; 1% at 49 rising to 8% at 25; 10% below.
    /// </summary>
    public static int FailPercent(int condition) =>
        condition >= WornFrom ? 0
        : condition >= DamagedFrom ? 1 + (WornFrom - 1 - condition) * 7 / (WornFrom - 1 - DamagedFrom)
        : 10;

    /// <summary>
    /// The chance, percent, that a use breaks it: from 25 down, 1% at 25 and a point more for each point lower
    /// (12% at 14), and certain at 0.
    /// </summary>
    public static int BreakPercent(int condition) =>
        condition > BreaksFrom ? 0 : condition <= 0 ? 100 : 1 + BreaksFrom - condition;

    /// <summary>The wear of one use by action, in tenths of a point, for steel against ordinary work.</summary>
    public static int BaseWearTenths(WearAction action) => action switch
    {
        WearAction.Chop => 5,
        WearAction.Cut => 3,
        WearAction.Dig => 4,
        WearAction.Pry => 10,
        WearAction.Impact => 40,
        WearAction.Fasten => 2,
        WearAction.Solder => 2,
        WearAction.Measure => 1,
        WearAction.Cook => 1,
        WearAction.Spray => 2,
        WearAction.Shoot => 3,
        _ => 0, // switching a light or radio on doesn't wear it: its batteries run down instead
    };

    /// <summary>How fast a material wears, as a percentage of steel's.</summary>
    public static int MaterialPercent(string material) => material switch
    {
        "steel" => 100,
        "brass" => 130,
        "aluminium" => 150,
        "rubber" => 200,
        "wood" => 200,
        "cloth" => 200,
        "plastic" => 250,
        "ceramic" => 300,
        "glass" => 400,
        _ => 100,
    };

    /// <summary>
    /// The wear of one use, tenths of a point: the action's, by the material's percentage, by what it works against
    /// (<paramref name="againstPercent"/>, 100 for ordinary work). At least a tenth for any action that wears.
    /// </summary>
    public static int WearTenths(WearAction action, string material, int againstPercent = 100)
    {
        int base_ = BaseWearTenths(action);
        if (base_ == 0)
            return 0;
        return Math.Max(1, base_ * MaterialPercent(material) * againstPercent / 10_000);
    }

    /// <summary>What digging in this ground does to a shovel, percent: sand is easy, roots hard.</summary>
    public static int DigAgainstPercent(CoverType cover) => cover switch
    {
        CoverType.Sand => 50,
        CoverType.Mud => 75,
        CoverType.Grass or CoverType.Ash => 100,
        CoverType.TallGrass or CoverType.Scrub or CoverType.Ferns => 120,
        CoverType.SparseJungle => 200,
        _ => 100,
    };

    /// <summary>
    /// What a tool does when it's used for a harvest or a recipe. By kind until items name their own uses: blades cut,
    /// the hatchet chops, the shovel digs, the crowbar prises, drivers fasten, the iron solders, the meter measures,
    /// the pot cooks, the speargun shoots; anything else is light work.
    /// </summary>
    public static WearAction ActionOf(ContentId tool) => tool.Value switch
    {
        "otherwild:ITM-TOL-012" => WearAction.Chop,
        "otherwild:knife" or "otherwild:machete" or "otherwild:bolt-cutters" or "otherwild:wire-cutters" => WearAction.Cut,
        "otherwild:ITM-TOL-011" => WearAction.Dig,
        "otherwild:crowbar" => WearAction.Pry,
        "otherwild:ITM-TOL-008" => WearAction.Solder,
        "otherwild:ITM-TOL-009" => WearAction.Measure,
        "otherwild:ITM-SUR-005" => WearAction.Cook,
        "otherwild:ITM-RNG-006" => WearAction.Shoot,
        "otherwild:fire-extinguisher" => WearAction.Spray,
        _ => WearAction.Fasten,
    };

    /// <summary>
    /// What a repair job lifts gear to: one band up (broken or failing to damaged, damaged to worn, worn to good). Null
    /// when it's good already and doesn't need it.
    /// </summary>
    public static int? RepairTo(int condition, bool broken) => BandOf(condition, broken) switch
    {
        ConditionBand.Broken or ConditionBand.Failing => 35,
        ConditionBand.Damaged => 60,
        ConditionBand.Worn => 100,
        _ => null,
    };

    /// <summary>How long a repair job takes, as a percentage of the recipe's time: the further gone, the longer.</summary>
    public static int RepairTimePercent(int condition, bool broken) => BandOf(condition, broken) switch
    {
        ConditionBand.Broken => 250,
        ConditionBand.Failing => 200,
        ConditionBand.Damaged => 150,
        _ => 100,
    };

    /// <summary>
    /// The years found gear has lain unused, by the state of the facility it's found in: a sector's seeded state, or
    /// for ADM's own sites (which have none) compromised.
    /// </summary>
    public static (int Min, int Max) AgeRange(string? state) => state switch
    {
        "State of the Art" => (0, 2),
        "Collapsing" => (5, 14),
        "Fallen" => (8, 20),
        "Derelict" => (12, 30),
        _ => (2, 8), // compromised, and ADM's sites
    };

    /// <summary>Found gear's condition, tenths: full, less its ageing for its years, give or take a few points.</summary>
    public static int AgedTenths(int ageingPerYear, int years, int jitterTenths) =>
        Math.Clamp(FullTenths - ageingPerYear * years * 10 + jitterTenths, 0, FullTenths);

    /// <summary>The chance, percent, that found gear this low is broken already: from 25 down, 4% a point (certain at 0).</summary>
    public static int FoundBrokenPercent(int condition) =>
        condition > BreaksFrom ? 0 : condition <= 0 ? 100 : Math.Min(100, (BreaksFrom + 1 - condition) * 4);
}
