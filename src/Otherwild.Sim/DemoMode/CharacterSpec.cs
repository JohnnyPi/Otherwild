using System.Globalization;
using Otherwild.Content;
using Otherwild.Sim.Actors;
using Otherwild.Sim.Campaigns;
using Otherwild.Sim.ContentIntegration;
using Otherwild.Sim.Core;

namespace Otherwild.Sim.DemoMode;

/// <summary>
/// The six attributes (decided 16 Nov), 1 to 5 each. Recorded with every demo run; they have no effect in play until
/// character creation (P8).
/// </summary>
public sealed record AttributeScores(int Strength = 3, int Agility = 3, int Endurance = 3, int Perception = 3, int Intellect = 3, int Nerve = 3)
{
    public const int Min = 1, Max = 5;

    /// <summary>The names, as a spec file writes them, in order.</summary>
    public static IReadOnlyList<string> Names { get; } = ["strength", "agility", "endurance", "perception", "intellect", "nerve"];

    /// <summary>The scores in <see cref="Names"/> order.</summary>
    public IReadOnlyList<int> Values => [Strength, Agility, Endurance, Perception, Intellect, Nerve];

    /// <summary>The same scores with one changed, by name.</summary>
    public AttributeScores With(string name, int value) => name switch
    {
        "strength" => this with { Strength = value },
        "agility" => this with { Agility = value },
        "endurance" => this with { Endurance = value },
        "perception" => this with { Perception = value },
        "intellect" => this with { Intellect = value },
        "nerve" => this with { Nerve = value },
        _ => throw new FormatException($"There's no attribute called '{name}'; use {string.Join(", ", Names)}."),
    };

    /// <summary>"STR 3 AGI 4 END 3 PER 2 INT 3 NRV 3".</summary>
    public string Short() => $"STR {Strength} AGI {Agility} END {Endurance} PER {Perception} INT {Intellect} NRV {Nerve}";
}

/// <summary>
/// A demo survivor until character creation exists (P8): a name, the six attributes, the eight skills the sim has, traits
/// and a kit. Skills and the kit are real in play; the attributes and traits are carried into the run's files and have
/// no effect until P8. Read from a small YAML file (<see cref="Parse"/>), rolled at random within a difficulty's
/// budget (<see cref="Random"/>), or the default (<see cref="Default"/>).
/// <code>
/// name: Ana Reyes
/// attributes:
///   endurance: 4
///   nerve: 2
/// skills:
///   first_aid: 2
///   electronics: 1
/// traits: [light-sleeper]
/// kit:
///   - daypack
///   - water-bottle x2
///   - otherwild:energy-bar x3
/// </code>
/// A kit line is an item ID (the <c>otherwild</c> namespace may be left out) and an optional count. Without a kit the
/// default kit is used.
/// </summary>
public sealed record CharacterSpec(string Name, AttributeScores Attributes, Skills Skills, IReadOnlyList<string> Traits,
    IReadOnlyList<(ContentId Kind, int Count)> Kit)
{
    /// <summary>The skill names a spec file uses, in <see cref="Skills"/>' order.</summary>
    public static IReadOnlyList<string> SkillNames { get; } =
        ["climbing", "rappelling", "driving", "electronics", "first_aid", "tracking", "stealth", "throwing"];

    /// <summary>The highest skill level (expert).</summary>
    public const int MaxSkill = 3;

    /// <summary>The namespace a bare kit ID takes: the base game's pack.</summary>
    public const string DefaultNamespace = "otherwild";

    /// <summary>
    /// The default kit: the testbed survivor's (a daypack with a first aid kit and a rope, three flares, a flashlight),
    /// plus a full water bottle, a full canteen, two energy bars and a lighter, so a demo survivor isn't dying of thirst
    /// before its first plan; and (D2) a hatchet, a knife and a tube of water tablets, so it can gather coconuts and
    /// firewood and make water safe. A placeholder until the shipwreck start's cargo (P7).
    /// </summary>
    public static IReadOnlyList<(ContentId Kind, int Count)> DefaultKit { get; } =
    [
        .. Loadout.TestbedSurvivor.Items,
        (OtherwildItems.WaterBottle, 1),
        (OtherwildItems.Canteen, 1),
        (OtherwildItems.EnergyBar, 2),
        (OtherwildItems.Lighter, 1),
        (BotKit.Hatchet, 1),
        (OtherwildItems.Knife, 1),
        (OtherwildItems.WaterTablets, 1),
    ];

    /// <summary>The default survivor: average attributes, the testbed survivor's skills, the default kit.</summary>
    public static CharacterSpec Default { get; } =
        new("Demo survivor", new AttributeScores(), Loadout.TestbedSurvivor.Skills, Array.Empty<string>(), DefaultKit);

    /// <summary>The loadout the run starts with: the skills and kit.</summary>
    public Loadout ToLoadout() => new(Name, Skills, Kit);

    /// <summary>The skill levels in <see cref="SkillNames"/> order.</summary>
    public static IReadOnlyList<int> SkillValues(Skills s) =>
        [s.Climbing, s.Rappelling, s.Driving, s.Electronics, s.FirstAid, s.Tracking, s.Stealth, s.Throwing];

    /// <summary>"first aid 2, electronics 1", or "none".</summary>
    public static string DescribeSkills(Skills s)
    {
        var parts = SkillNames.Zip(SkillValues(s)).Where(p => p.Second > 0).Select(p => $"{p.First.Replace('_', ' ')} {p.Second}").ToList();
        return parts.Count == 0 ? "none" : string.Join(", ", parts);
    }

    /// <summary>A one-line description for reports: "Ana Reyes (STR 3 … NRV 2; first aid 2; traits: light-sleeper)".</summary>
    public string Describe() =>
        $"{Name} ({Attributes.Short()}; {DescribeSkills(Skills)}{(Traits.Count > 0 ? "; traits: " + string.Join(", ", Traits) : "")})";

    private static Skills WithSkill(Skills s, string name, int value) => name switch
    {
        "climbing" => s with { Climbing = value },
        "rappelling" => s with { Rappelling = value },
        "driving" => s with { Driving = value },
        "electronics" => s with { Electronics = value },
        "first_aid" => s with { FirstAid = value },
        "tracking" => s with { Tracking = value },
        "stealth" => s with { Stealth = value },
        "throwing" => s with { Throwing = value },
        _ => throw new FormatException($"There's no skill called '{name}'; use {string.Join(", ", SkillNames)}."),
    };

    /// <summary>
    /// Reads a spec file. Throws <see cref="FormatException"/> naming the problem: an unknown key, attribute, skill or
    /// item, or a number out of range. Item IDs are checked against the catalog the run will use.
    /// </summary>
    public static CharacterSpec Parse(string yaml, ItemCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        if (SpecYaml.Read(yaml) is not Dictionary<string, object> root)
            throw new FormatException("A character file is a mapping (name:, attributes:, skills:, traits:, kit:).");
        foreach (string key in root.Keys)
        {
            if (key is not ("name" or "attributes" or "skills" or "traits" or "kit"))
                throw new FormatException($"Unknown key '{key}'; a character has name, attributes, skills, traits and kit.");
        }
        string name = root.TryGetValue("name", out object? n) && n is string text && text.Trim().Length > 0 ? text.Trim() : Default.Name;

        var attributes = new AttributeScores();
        if (root.TryGetValue("attributes", out object? a))
        {
            foreach (var (key, value) in Mapping(a, "attributes"))
                attributes = attributes.With(key, Number(value, $"attribute {key}", AttributeScores.Min, AttributeScores.Max));
        }

        var skills = Skills.None;
        if (root.TryGetValue("skills", out object? s))
        {
            foreach (var (key, value) in Mapping(s, "skills"))
                skills = WithSkill(skills, key, Number(value, $"skill {key}", 0, MaxSkill));
        }

        var traits = new List<string>();
        if (root.TryGetValue("traits", out object? t))
        {
            foreach (object trait in Sequence(t, "traits"))
                traits.Add(trait as string ?? throw new FormatException("Each trait is a name."));
        }

        IReadOnlyList<(ContentId, int)> kit = DefaultKit;
        if (root.TryGetValue("kit", out object? k))
        {
            var lines = new List<(ContentId, int)>();
            foreach (object line in Sequence(k, "kit"))
                lines.Add(KitLine(line as string ?? throw new FormatException("Each kit line is an item ID and an optional count."), catalog));
            kit = lines;
        }
        return new CharacterSpec(name, attributes, skills, traits, kit);
    }

    private static IEnumerable<(string Key, object Value)> Mapping(object node, string what) =>
        node is Dictionary<string, object> map
            ? map.Select(kv => (kv.Key, kv.Value))
            : throw new FormatException($"'{what}' is a mapping of names to numbers.");

    private static IEnumerable<object> Sequence(object node, string what) =>
        node is List<object> list ? list : throw new FormatException($"'{what}' is a list.");

    private static int Number(object value, string what, int min, int max)
    {
        if (value is not string text || !int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int number))
            throw new FormatException($"The {what} is a whole number.");
        if (number < min || number > max)
            throw new FormatException($"The {what} is {number}; it must be {min} to {max}.");
        return number;
    }

    /// <summary>"water-bottle x2", "otherwild:energy-bar" or "flare 3".</summary>
    private static (ContentId, int) KitLine(string line, ItemCatalog catalog)
    {
        string[] parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length is 0 or > 2)
            throw new FormatException($"Kit line '{line}': an item ID and an optional count (\"water-bottle x2\").");
        ContentId id = catalog.Find(parts[0], DefaultNamespace)?.Id
            ?? throw new FormatException($"Kit line '{line}': there's no item {parts[0]}.");
        int count = 1;
        if (parts.Length == 2)
        {
            string c = parts[1].StartsWith('x') ? parts[1][1..] : parts[1];
            if (!int.TryParse(c, NumberStyles.Integer, CultureInfo.InvariantCulture, out count) || count < 1 || count > 99)
                throw new FormatException($"Kit line '{line}': the count is 1 to 99.");
        }
        return (id, count);
    }

    /// <summary>The points a random build spends with no budget to count (unlimited).</summary>
    public const int UnlimitedPoints = 30;

    /// <summary>Points every random build has on top of its difficulty's budget (a first guess until P8's point-buy).</summary>
    public const int BasePoints = 10;

    /// <summary>
    /// A random survivor, rolled from the run's stream within a difficulty's budget (<see cref="DifficultyRules.PointBudget"/>):
    /// every attribute starts at 2 and every skill at 0; points (<see cref="BasePoints"/> plus the budget, or
    /// <see cref="UnlimitedPoints"/> for unlimited) buy +1 to an attribute for 1 point (to 5) or +1 to a skill for 2 (to
    /// expert). A negative budget takes attributes down instead, to 1. The kit is the default kit. The same seed always
    /// rolls the same survivor. A first guess until P8's point-buy and random builds.
    /// </summary>
    public static CharacterSpec Random(Rng rng, CampaignDifficulty difficulty, int runNumber)
    {
        ArgumentNullException.ThrowIfNull(rng);
        int points = DifficultyRules.PointBudget(difficulty) is { } budget ? BasePoints + budget : UnlimitedPoints;
        int[] attributes = [2, 2, 2, 2, 2, 2];
        int[] skills = new int[SkillNames.Count];
        for (int guard = 0; points < 0 && guard < 100; guard++)
        {
            int i = rng.NextInt(attributes.Length);
            if (attributes[i] > AttributeScores.Min)
            {
                attributes[i]--;
                points++;
            }
        }
        for (int guard = 0; points > 0 && guard < 1000; guard++)
        {
            bool skill = points >= 2 && rng.Chance(2, 5);
            if (skill)
            {
                int i = rng.NextInt(skills.Length);
                if (skills[i] < MaxSkill)
                {
                    skills[i]++;
                    points -= 2;
                }
            }
            else
            {
                int i = rng.NextInt(attributes.Length);
                if (attributes[i] < AttributeScores.Max)
                {
                    attributes[i]++;
                    points--;
                }
            }
        }
        var scores = new AttributeScores(attributes[0], attributes[1], attributes[2], attributes[3], attributes[4], attributes[5]);
        var rolled = new Skills(skills[0], skills[1], skills[2], skills[3], skills[4], skills[5], skills[6], skills[7]);
        return new CharacterSpec($"Random survivor {runNumber}", scores, rolled, Array.Empty<string>(), DefaultKit);
    }
}
