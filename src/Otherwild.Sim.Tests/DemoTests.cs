using System.Text.Json.Nodes;
using Otherwild.Sim.Actors;
using Otherwild.Sim.Campaigns;
using Otherwild.Sim.Core;
using Otherwild.Sim.DemoMode;
using Otherwild.Sim.Injuries;
using Otherwild.Sim.World;
using Otherwild.Sim.World.Generation;
using Xunit;

namespace Otherwild.Sim.Tests;

/// <summary>
/// Demo mode, D0 and D1: a run plays the island headless and writes its files; the survivor bot scores its drives,
/// keeps to a plan unless something clearly better comes up, says why in its trace, and plays the same every time on
/// the same seeds; characters come from a small YAML file or a seeded roll; the batch report and compare read back.
/// </summary>
public class DemoTests
{
    private const string Island = "Default";

    private static IslandWorld World => TestIslands.World(Island);

    // ---------- characters ----------

    [Fact]
    public void ACharacterFile_GivesTheNameAttributesSkillsTraitsAndKit()
    {
        const string yaml = """
            name: Ana Reyes
            attributes:
              endurance: 4
              nerve: 2
            skills:
              first_aid: 2
              electronics: 1
            traits: [light-sleeper]
            kit:
              - daypack
              - water-bottle x2
              - otherwild:energy-bar 3
            """;
        CharacterSpec spec = CharacterSpec.Parse(yaml, TestContent.Catalog);
        Assert.Equal("Ana Reyes", spec.Name);
        Assert.Equal(new AttributeScores(Endurance: 4, Nerve: 2), spec.Attributes);
        Assert.Equal(new Skills(FirstAid: 2, Electronics: 1), spec.Skills);
        Assert.Equal(new[] { "light-sleeper" }, spec.Traits);
        Assert.Equal(3, spec.Kit.Count);
        Assert.Equal(("otherwild:water-bottle", 2), (spec.Kit[1].Kind.Value, spec.Kit[1].Count));
        Assert.Equal(("otherwild:energy-bar", 3), (spec.Kit[2].Kind.Value, spec.Kit[2].Count));
        Assert.Contains("first aid 2", spec.Describe());

        // without a kit, the default kit; without a name, the default name
        CharacterSpec bare = CharacterSpec.Parse("skills:\n  climbing: 3\n", TestContent.Catalog);
        Assert.Equal(CharacterSpec.Default.Name, bare.Name);
        Assert.Same(CharacterSpec.DefaultKit, bare.Kit);
    }

    [Theory]
    [InlineData("name: x\nluck: 3\n", "Unknown key 'luck'")]
    [InlineData("skills:\n  hacking: 1\n", "no skill called 'hacking'")]
    [InlineData("attributes:\n  strength: 6\n", "must be 1 to 5")]
    [InlineData("kit:\n  - unobtainium\n", "there's no item unobtainium")]
    [InlineData("name: !!str Ana\n", "tags aren't allowed")]
    [InlineData("name: &a Ana\ntraits: [*a]\n", "aliases aren't allowed")]
    public void ACharacterFile_IsRefusedWithTheReason(string yaml, string reason)
    {
        var problem = Assert.Throws<FormatException>(() => CharacterSpec.Parse(yaml, TestContent.Catalog));
        Assert.Contains(reason, problem.Message);
    }

    [Fact]
    public void ARandomCharacter_IsSeededAndSpendsItsDifficultysBudget()
    {
        CharacterSpec first = CharacterSpec.Random(new Rng(42), CampaignDifficulty.Normal, 1);
        CharacterSpec again = CharacterSpec.Random(new Rng(42), CampaignDifficulty.Normal, 1);
        Assert.Equal(first.Attributes, again.Attributes);
        Assert.Equal(first.Skills, again.Skills);

        foreach (CampaignDifficulty difficulty in Enum.GetValues<CampaignDifficulty>())
        {
            for (ulong seed = 1; seed <= 20; seed++)
            {
                CharacterSpec spec = CharacterSpec.Random(new Rng(seed), difficulty, 1);
                Assert.All(spec.Attributes.Values, a => Assert.InRange(a, AttributeScores.Min, AttributeScores.Max));
                Assert.All(CharacterSpec.SkillValues(spec.Skills), s => Assert.InRange(s, 0, CharacterSpec.MaxSkill));
                int spent = spec.Attributes.Values.Sum(a => a - 2) + 2 * CharacterSpec.SkillValues(spec.Skills).Sum();
                int points = DifficultyRules.PointBudget(difficulty) is { } budget ? CharacterSpec.BasePoints + budget : CharacterSpec.UnlimitedPoints;
                Assert.InRange(spent, Math.Min(points, 0) - 1, points); // a point may be left over when only a skill would do
                if (points > 0)
                    Assert.True(spent >= points - 1, $"{difficulty} seed {seed} spent {spent} of {points}");
            }
        }
    }

    // ---------- personalities ----------

    [Fact]
    public void Personalities_JitterBySeedWithinATenth_AndMixedTakesEachInTurn()
    {
        foreach (Personality p in Personalities.All)
        {
            PersonalityProfile base_ = Personalities.Of(p);
            PersonalityProfile a = base_.Jittered(new Rng(7).Fork("demo:personality"));
            PersonalityProfile b = base_.Jittered(new Rng(7).Fork("demo:personality"));
            Assert.Equal(a, b);
            foreach (Drive drive in Enum.GetValues<Drive>())
                Assert.InRange(a.Weight(drive), base_.Weight(drive) * 0.9 - 1e-9, base_.Weight(drive) * 1.1 + 1e-9);
            Assert.NotEqual(a, base_.Jittered(new Rng(8).Fork("demo:personality")));
            Assert.Equal(p, Personalities.Parse(p.Key()));
        }
        Assert.Null(Personalities.Parse("bogus"));
        var mixed = Enumerable.Range(1, 7).Select(run => Personalities.ForRun(null, run)).ToList();
        Assert.Equal(Personalities.All.Append(Personality.Cautious).ToArray(), mixed);
        Assert.Equal(Personality.Tinkerer, Personalities.ForRun(Personality.Tinkerer, 5));
    }

    // ---------- a run (D0) ----------

    [Fact]
    public void AWaitingRun_WritesItsFilesAndTimesOutAtTheLimit()
    {
        var events = new StringWriter();
        var decisions = new StringWriter();
        var vitals = new StringWriter();
        var settings = new DemoSettings { Bot = DemoBot.Wait, Hours = 6 };
        DemoRunResult result = DemoRun.Play(TestContent.Registry, World, settings, 1, new DemoRunOutput(events, decisions, vitals));

        Assert.Equal(DemoOutcome.TimedOut, result.Outcome);
        Assert.Equal("day limit", result.CauseOrRoute);
        Assert.Equal(6, result.HoursSurvived, 3);
        Assert.Equal(DemoRun.RunSeed(7, 1), result.RunSeed);
        Assert.InRange(result.Actions, 6 * 60 - 1, 6 * 60 + 1); // a game minute a turn
        Assert.Equal(0, result.Decisions);

        string[] rows = Lines(vitals);
        Assert.Equal(DemoLog.VitalsHeader, rows[0]);
        Assert.Equal(1 + 7, rows.Length); // hours 0 to 6
        Assert.StartsWith("6,day 1 14:00,", rows[^1]);

        string[] lines = Lines(events);
        Assert.NotEmpty(lines);
        foreach (string line in lines)
        {
            JsonNode node = JsonNode.Parse(line)!;
            Assert.NotNull(node["id"]);
            Assert.NotNull(node["type"]);
            Assert.NotEqual("actor.acted", (string?)node["type"]); // only counted unless every event is asked for
        }
        Assert.Empty(Lines(decisions));
        JsonNode summary = JsonNode.Parse(result.ToJson())!;
        Assert.Equal("timed out", (string?)summary["outcome"]);
        Assert.Equal(result.StateHash.ToString("X16"), (string?)summary["stateHash"]);
    }

    [Fact]
    public void ASurvivorRun_PlaysTheSameEveryTimeOnTheSameSeeds()
    {
        var settings = new DemoSettings { Chosen = Personality.Explorer, Hours = 2 };
        var first = new StringWriter();
        var again = new StringWriter();
        DemoRunResult a = DemoRun.Play(TestContent.Registry, World, settings, 3, new DemoRunOutput(Decisions: first));
        DemoRunResult b = DemoRun.Play(TestContent.Registry, World, settings, 3, new DemoRunOutput(Decisions: again));

        Assert.Equal(a.StateHash, b.StateHash);
        Assert.Equal(first.ToString(), again.ToString());
        Assert.True(a.Decisions > 0);
        Assert.True(a.DistanceM > 50, $"walked only {a.DistanceM:0} m");
        Assert.True(a.DriveShares[(int)Drive.Exploration] > 0.5, "an explorer in good shape spends its morning exploring");
        Assert.Equal(1, a.DriveShares.Sum(), 6);
        string[] trace = Lines(first);
        Assert.Equal("explore", (string?)JsonNode.Parse(trace[0])!["goal"]);
        Assert.Equal("end", (string?)JsonNode.Parse(trace[^1])!["goal"]);
    }

    // ---------- the bot (D1) ----------

    /// <summary>A survivor at the beach camp played by a bot, and the decisions it writes.</summary>
    private static (Simulation Sim, Actor You, SurvivorBot Bot, List<DecisionRecord> Trace) Landed(Personality personality, NeedsStart? needs = null)
    {
        var trace = new List<DecisionRecord>();
        var (x, y, _) = DemoRun.Landing(World, TestContent.Registry, "camp");
        var bot = new SurvivorBot(Personalities.Of(personality), (x, y), trace: trace.Add);
        Simulation sim = IslandExpedition.Start(TestContent.NewSession(), World, TestIslands.Chunker(Island),
            new IslandStart(x, y, RunSeed: 11), bot, FeatureIndex.Build(World), CharacterSpec.Default.ToLoadout());
        Actor you = sim.Actors.Single();
        sim.UseNeeds(you, needs);
        return (sim, you, bot, trace);
    }

    /// <summary>Plays on for a while as a demo run does: the window following the survivor, a requested route taken.</summary>
    private static void PlayFor(Simulation sim, Actor you, SurvivorBot bot, int seconds)
    {
        long until = sim.CurrentTick + Ticks.FromSeconds(seconds);
        IslandWindow window = sim.Session.Island!;
        while (sim.CurrentTick < until && !you.IsGone)
        {
            Assert.Equal(StepResult.Acted, sim.Step());
            if (!you.IsGone)
                window.Follow(sim, you);
            if (bot.RequestedRoute is { } route && !you.IsGone)
                sim.Extract(you, route);
        }
    }

    [Fact]
    public void ThirstInTheRed_IsSeenToFirst_FromThePack()
    {
        var (sim, you, bot, trace) = Landed(Personality.Explorer, new NeedsStart(ThirstMl: 4000));
        Assert.True(sim.NeedStage(you, NeedKind.Thirst) >= 3);
        PlayFor(sim, you, bot, 60);

        DecisionRecord first = trace[0];
        Assert.Equal("drink", first.Goal);
        Assert.Equal(Drive.Survival, first.Drive);
        Assert.StartsWith("thirst ", first.Why);
        Assert.True(first.Score > 1, "a need in the red wins whatever the weights");
        Assert.True(first.Drives[Drive.Exploration] > 0, "the trace has every drive's score");
        Assert.True(you.Needs!.ThirstMl < 4000, $"still {you.Needs.ThirstMl} ml short");
    }

    [Fact]
    public void ABleed_InterruptsExploring_AndTheTraceSaysSo()
    {
        var (sim, you, bot, trace) = Landed(Personality.Explorer);
        PlayFor(sim, you, bot, 20);
        Assert.Equal("explore", bot.CurrentGoal);

        sim.Injure(you, BodySection.LeftArm, Severity.Red, bleeding: true, "a test cut"); // only a red wound bleeds
        Assert.Equal(1, you.Health.BleedingWounds);
        PlayFor(sim, you, bot, 20);

        DecisionRecord tend = Assert.Single(trace, d => d.Goal == "tend wounds" && d.LastEnded is not null && d.LastEnded.StartsWith("explore: interrupted"));
        Assert.Equal("bleeding", tend.Why);
        Assert.Equal(1, bot.Interruptions);
        Assert.Equal(1, bot.Endings["explore: interrupted"]);
    }

    [Fact]
    public void AKnownRoute_IsTaken_SoonestByASprinter()
    {
        var (sim, you, bot, trace) = Landed(Personality.Sprinter);
        bot.LearnRoute(DemoRun.DebugRoute);
        PlayFor(sim, you, bot, 10);

        Assert.True(you.HasEscaped);
        Assert.Equal(DemoRun.DebugRoute, you.EscapedVia!.Name);
        Assert.Equal("extract", trace[0].Goal);
        Assert.Equal(Drive.Extraction, trace[0].Drive);
    }

    // ---------- the batch's files ----------

    private static DemoRunResult Fake(int run, string personality, DemoOutcome outcome, double hours, string cause = "thirst") => new()
    {
        Run = run,
        IslandSeed = 7,
        RunSeed = DemoRun.RunSeed(7, run),
        Personality = personality,
        Character = "Ana Reyes (STR 3, a comma)",
        Difficulty = "normal",
        Bot = "survivor",
        AllSeeing = true,
        Start = "the beach camp",
        Outcome = outcome,
        CauseOrRoute = cause,
        HoursSurvived = hours,
        DistanceM = hours * 100,
        DriveShares = [0.5, 0.5, 0, 0],
        Endings = new Dictionary<string, int> { ["explore: failed: found no way there"] = run },
    };

    [Fact]
    public void TheBatchFiles_ReadBack_AndCompareShowsWhatMoved()
    {
        var before = new[] { Fake(1, "explorer", DemoOutcome.Died, 30), Fake(2, "explorer", DemoOutcome.TimedOut, 50), Fake(3, "cautious", DemoOutcome.Died, 20) };
        var after = new[] { Fake(1, "explorer", DemoOutcome.TimedOut, 60), Fake(2, "explorer", DemoOutcome.TimedOut, 80) };
        string csv = DemoReport.Csv(before);
        string[] rows = csv.TrimEnd('\n').Split('\n');
        Assert.Equal(4, rows.Length);
        List<string> header = DemoLog.SplitCsv(rows[0]);
        List<string> row = DemoLog.SplitCsv(rows[1]);
        Assert.Equal(header.Count, row.Count);
        Assert.Equal("Ana Reyes (STR 3, a comma)", row[header.IndexOf("character")]);
        Assert.Equal("died", row[header.IndexOf("outcome")]);

        string compare = DemoReport.Compare(csv, DemoReport.Csv(after), "before", "after");
        Assert.Contains("## Explorer (2 vs 2 runs)", compare);
        Assert.Contains("| hours survived | 40 | 70 | +30 |", compare);
        Assert.DoesNotContain("Cautious", compare); // only in one batch

        string report = DemoReport.Markdown(before, new DemoBatchInfo(new DemoSettings { AllSeeing = true, Chosen = null }, "Crosswake Island",
            new DateTime(2026, 12, 2), 12, Array.Empty<string>()));
        Assert.Contains("ALL-SEEING", report);
        Assert.Contains("- thirst: 2", report);
        Assert.Contains("- explore: failed: found no way there: 6", report);
        Assert.Contains("[run-002](run-002/summary.json)", report);
    }

    private static string[] Lines(StringWriter writer) =>
        writer.ToString().Replace("\r\n", "\n").Split('\n', StringSplitOptions.RemoveEmptyEntries);
}
