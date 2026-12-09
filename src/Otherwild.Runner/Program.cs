using Otherwild.Sim;
using Otherwild.Sim.Ai;
using Otherwild.Sim.Core;
using Otherwild.Sim.Demo;
using Otherwild.Sim.DemoMode;
using Otherwild.Sim.Scenarios;
using Otherwild.Sim.Snapshots;
using Otherwild.Sim.Testing;
using Otherwild.Sim.World;
using OwContent = Otherwild.Content;
using Gen = Otherwild.Sim.World.Generation;

// Usage: Otherwild.Runner [seed] [seconds] [map file] [weather]
//    or: Otherwild.Runner batch [runs per option] [minutes] [weather] [options] [map file]
//    or: Otherwild.Runner island validate [first seed] [count] [scale]
//    or: Otherwild.Runner content validate [--path <packs folder or pack folder>] [--runtime]
//    or: Otherwild.Runner content mods [--packs <folder>] [--mods <folder>] [--order <load_order.yaml> | --enable <id,id,...>]
//    or: Otherwild.Runner demo [--island <seed>] [--runs N] [--personality <name>|mixed] [--character <file.yaml> | --random]
//                              [--difficulty normal] [--days 7] [--all-seeing] [--jobs N] [--out <folder>] [--start camp|yard|x,y]
//                              [--bot survivor|wait] [--keep-saves] [--all-events] [--scale 100]
//    or: Otherwild.Runner demo compare <batch folder or runs.csv A> <B>
//    or: Otherwild.Runner fixture [--out <file>]
// Fixture (step 1.12) is a one-off: it plays a short fixed expedition on Crosswake Island and writes the save to
// src/Otherwild.Sim.Tests/Fixtures/expedition-v1.ows, a save of today's format for step 2.14's migrations to be
// tested against. Commit the file once; it's never meant to be written again.
// Demo mode (D0, D1) lets a bot play the island headless, each run in a session of its own, and writes
// reports/demo-<time>/ under the repo: report.md and runs.csv for the batch, and per run summary.json, events.jsonl
// (the committed events; the survivor's every turn only with --all-events), decisions.jsonl (each choice the bot made
// and why) and vitals.csv (each game hour), plus save.ows with --keep-saves. Compare writes reports/compare-<time>.md.
// Island mode generates islands from count seeds starting at first seed (defaults 1, 200, 100% scale),
// measures each one, walks the routes between its key sites, runs the seed checks (IslandChecks), and
// writes reports/island-<time>/report.md and seeds.csv under the repo.
// Batch mode plays the testbed with a scripted player per escape option (with and without NPCs) and
// writes reports/batch-<time>/report.md and runs.csv under the repo. Use "-" for any default:
// runs 30, minutes 5, the map's own weather, all options (or a comma list: vehicle,jungle,building,
// rappel,flare,tower), the testbed map.
// With no map file, it looks for godot/Maps/testbed.owmap above the program folder,
// and falls back to the built-in demo map if it can't find one. Pass "-" as the map file to use
// that default while still choosing the weather.
// Weather (optional): clear, rain, storm or fog, overriding the map's own weather line.
// Content mode loads YAML content packs (default: content/packs above the program folder) with the content
// library, prints every diagnostic, and exits 1 if there are errors. --runtime also requires every definition
// to be runtime-ready (all its handlers implemented), as the game does at startup (step 2.1).
// Content mods (M0) loads a mod set the way the game does: the built-in packs (default content/packs) and a mods folder
// (default content/mods, if there is one), in the order a load_order.yaml gives (or --enable's list; with neither, only
// the default pack), and prints the load report: what loaded in which order, every override, and what was rejected and why.
// It exits 1 if nothing loaded, 0 otherwise (a rejected mod is in the report, not a failure).
// Every other mode plays: items come from content/packs (P2b), so that's loaded first, as the game does.
if (args.Length > 0 && args[0] == "content")
{
    Environment.ExitCode = RunContent(args.Skip(1).ToArray());
    return;
}
OwContent.ContentRegistry? content = LoadContent();
if (content is null)
{
    Environment.ExitCode = 2;
    return;
}
if (args.Length > 0 && args[0] == "batch")
{
    RunBatch(args.Skip(1).ToArray(), content);
    return;
}
if (args.Length > 0 && args[0] == "island")
{
    RunIsland(args.Skip(1).ToArray());
    return;
}
if (args.Length > 0 && args[0] == "demo")
{
    Environment.ExitCode = RunDemo(args.Skip(1).ToArray(), content);
    return;
}
if (args.Length > 0 && args[0] == "fixture")
{
    Environment.ExitCode = RunFixture(args.Skip(1).ToArray(), content);
    return;
}

ulong seed = args.Length > 0 && ulong.TryParse(args[0], out var parsedSeed) ? parsedSeed : 12345UL;
int seconds = args.Length > 1 && int.TryParse(args[1], out var parsedSeconds) ? parsedSeconds : 60;
string? mapPath = args.Length > 2 && args[2] != "-" ? args[2] : FindUp(Path.Combine("godot", "Maps", "testbed.owmap"));
WeatherSettings? weatherOverride = args.Length > 3 ? ParseWeather(args[3]) : null;

Simulation sim;
var session = new WorldSession(content);
if (mapPath is not null)
{
    sim = ScenarioBuilder.Build(session, MapFile.Parse(File.ReadAllText(mapPath), session.Catalog), seed);
    Console.WriteLine($"Otherwild sim {SimInfo.Version} | {Path.GetFileName(mapPath)} | seed {seed} | {seconds}s of game time");
}
else
{
    sim = DemoWorld.Create(session, seed);
    Console.WriteLine($"Otherwild sim {SimInfo.Version} | demo map (no testbed found) | seed {seed} | {seconds}s of game time");
}

if (weatherOverride is not null)
    sim.SetWeather(weatherOverride);
int strikes = 0;
sim.LightningStruck += _ => strikes++;
Console.WriteLine($"Weather: {sim.Weather.Settings.Describe()}");

Console.WriteLine();
Console.WriteLine("Start (map-file cover characters; @ you, h NPC, T rex, R raptor):");
PrintMap(sim);

// Run a second at a time, logging what each creature and person is doing whenever it changes.
var brains = sim.Actors.Where(a => a.Controller is CreatureBrain or HumanBrain).ToList();
var player = sim.Actors.FirstOrDefault(a => a.Glyph == '@');
var director = new Director();
var lastDescription = new Dictionary<int, string>();
int logged = 0;
const int MaxLogLines = 60;
if (brains.Count > 0)
{
    Console.WriteLine();
    Console.WriteLine("Activity:");
}
for (int second = 1; second <= seconds; second++)
{
    sim.RunUntil(Ticks.FromSeconds(second));
    if (player is not null)
        director.Update(sim, player);
    foreach (var creature in brains)
    {
        string description = creature.IsDead ? "dead" : creature.Controller switch
        {
            CreatureBrain rex => rex.Describe(sim),
            HumanBrain person => person.Mood.ToString().ToLowerInvariant() + (person.RefusingOrder ? ", ignoring orders" : ""),
            _ => "",
        };
        if (lastDescription.TryGetValue(creature.Id, out var previous) && previous == description)
            continue;
        lastDescription[creature.Id] = description;
        if (logged++ < MaxLogLines)
            Console.WriteLine($"  {Ticks.Format(sim.CurrentTick),8}  {creature.Name}: {description}");
    }
}
if (logged > MaxLogLines)
    Console.WriteLine($"  ... and {logged - MaxLogLines} more changes");

Console.WriteLine();
Console.WriteLine($"After {Ticks.Format(sim.CurrentTick)} and {sim.ActionsResolved} actions:");
PrintMap(sim);

Console.WriteLine();
foreach (var actor in sim.Actors)
    Console.WriteLine($"  {actor.Glyph} {actor.Name,-11} at {actor.Position}, next turn at {Ticks.Format(actor.NextActTick)}");

Console.WriteLine();
if (player is not null)
{
    Console.WriteLine($"Director: tension now {director.Tension}, peak {director.PeakSoFar}");
    Console.WriteLine(player.IsDead
        ? $"{player.Name} died at {Ticks.Format(player.Health.DiedTick)}: {player.Health.DeathCause}."
        : $"{player.Name} is alive; wounds: {Wounds(player)}.");
}
Console.WriteLine($"Weather: {sim.Weather.Settings.Describe()}; {strikes} lightning strike(s); "
    + $"{sim.ScentMarks.Count} scent marks on the ground.");
Console.WriteLine($"State hash: {sim.ComputeStateHash():X16}");

static void PrintMap(Simulation sim)
{
    for (int y = 0; y < sim.Map.Height; y++)
    {
        var line = new char[sim.Map.Width];
        for (int x = 0; x < sim.Map.Width; x++)
        {
            var p = new TilePos(x, y);
            line[x] = sim.ActorAt(p)?.Glyph ?? Covers.Get(sim.Cover[p]).FileChar;
        }
        Console.WriteLine("  " + new string(line));
    }
}

static string Wounds(Otherwild.Sim.Actors.Actor actor)
{
    var hurt = Enum.GetValues<Otherwild.Sim.Injuries.BodySection>()
        .Where(s => actor.Health[s].Severity != Otherwild.Sim.Injuries.Severity.Green)
        .Select(s => $"{Otherwild.Sim.Injuries.InjuryRules.Name(s)} {actor.Health[s].Severity.ToString().ToLowerInvariant()}"
            + (actor.Health[s].Bleeding ? " (bleeding)" : ""))
        .ToList();
    return hurt.Count == 0 ? "none" : string.Join(", ", hurt);
}

static WeatherSettings? ParseWeather(string name) => name.ToLowerInvariant() switch
{
    "-" or "map" => null,
    "clear" => WeatherSettings.Clear,
    "rain" => new WeatherSettings(RainPercent: 70, WindFrom: Direction.East, WindSpeed: 5),
    "storm" => WeatherSettings.TestbedStorm,
    "fog" => new WeatherSettings(FogPercent: 70),
    _ => throw new ArgumentException($"Unknown weather '{name}'; use clear, rain, storm, fog or map."),
};

static void RunBatch(string[] args, OwContent.ContentRegistry content)
{
    string Arg(int i) => i < args.Length ? args[i] : "-";
    int runs = int.TryParse(Arg(0), out int r) && r > 0 ? r : 30;
    int minutes = int.TryParse(Arg(1), out int m) && m > 0 ? m : 5;
    var weather = ParseWeather(Arg(2));
    var plans = new List<EscapePlan>();
    if (Arg(3) == "-")
    {
        plans.AddRange(EscapePlans.All);
    }
    else
    {
        foreach (string key in Arg(3).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var match = EscapePlans.All.Where(p => p.Key() == key).ToList();
            if (match.Count == 0)
                throw new ArgumentException($"Unknown option '{key}'; use vehicle, jungle, building, rappel, flare or tower.");
            plans.Add(match[0]);
        }
    }
    string mapPath = Arg(4) != "-" ? Arg(4)
        : FindUp(Path.Combine("godot", "Maps", "testbed.owmap")) ?? throw new FileNotFoundException("Could not find godot/Maps/testbed.owmap.");
    string mapText = File.ReadAllText(mapPath);
    var mapWeather = weather ?? MapFile.Parse(mapText, Otherwild.Sim.Actors.ItemCatalog.For(content)).StartingWeather;
    long limit = Ticks.FromSeconds(minutes * 60);

    int total = plans.Count * 2 * runs;
    Console.WriteLine($"Batch: {plans.Count} option(s) x with/without NPCs x {runs} seeds = {total} runs of up to {minutes} min");
    Console.WriteLine($"Map {Path.GetFileName(mapPath)}, weather: {mapWeather.Describe()}");
    var clock = System.Diagnostics.Stopwatch.StartNew();
    int lastShown = -1;
    var gate = new object();
    var results = BatchRunner.RunAll(content, mapText, plans, runs, limit, weather, firstSeed: 1, progress: (done, all) =>
    {
        int percent = done * 100 / all;
        lock (gate)
        {
            if (percent / 10 == lastShown / 10 && done != all)
                return;
            lastShown = percent;
            Console.WriteLine($"  {percent,3}%  ({done}/{all} runs, {clock.Elapsed.TotalSeconds:0}s)");
        }
    });

    var settings = new BatchSettings(Path.GetFileName(mapPath), mapWeather.Describe(), runs, limit, FirstSeed: 1);
    string root = Path.GetDirectoryName(FindUp("Otherwild.sln") ?? mapPath) ?? ".";
    string folder = Path.Combine(root, "reports", $"batch-{DateTime.Now:yyyyMMdd-HHmmss}");
    Directory.CreateDirectory(folder);
    string reportPath = Path.Combine(folder, "report.md");
    string csvPath = Path.Combine(folder, "runs.csv");
    File.WriteAllText(reportPath, BatchReport.Markdown(results, settings));
    File.WriteAllText(csvPath, BatchReport.Csv(results));

    Console.WriteLine();
    Console.Write(BatchReport.ConsoleSummary(results));
    Console.WriteLine();
    Console.WriteLine($"Done in {clock.Elapsed.TotalSeconds:0}s.");
    Console.WriteLine($"Report: {reportPath}");
    Console.WriteLine($"Runs:   {csvPath}");
}

static void RunIsland(string[] args)
{
    string Arg(int i) => i < args.Length ? args[i] : "-";
    if (Arg(0) != "validate")
        throw new ArgumentException($"Unknown island command '{Arg(0)}'; use: island validate [first seed] [count] [scale].");
    var invariant = System.Globalization.CultureInfo.InvariantCulture;
    uint first = uint.TryParse(Arg(1), out uint f) ? f : 1;
    int count = int.TryParse(Arg(2), out int c) && c > 0 ? c : 200;
    double scale = double.TryParse(Arg(3), System.Globalization.NumberStyles.Float, invariant, out double s) && s > 0 ? s : 100;

    Console.WriteLine($"Island validation: {count} seeds from {first} at {scale.ToString("0.#", invariant)}% scale, "
        + $"{Environment.ProcessorCount} at a time");
    var clock = System.Diagnostics.Stopwatch.StartNew();
    var results = new Gen.IslandSeedResult[count];
    int done = 0;
    var gate = new object();
    Parallel.For(0, count, i =>
    {
        uint islandSeed = unchecked(first + (uint)i);
        var one = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            var world = Gen.IslandWorld.Generate(new Gen.IslandParams { Seed = islandSeed, Scale = scale });
            var measures = world.Measures();
            var validation = world.Validate();
            results[i] = new Gen.IslandSeedResult(islandSeed, measures.Stats, one.Elapsed.TotalSeconds,
                Reach: measures.Reach, Validation: validation, Program: measures.Program);
        }
        catch (Exception e)
        {
            results[i] = new Gen.IslandSeedResult(islandSeed, null, one.Elapsed.TotalSeconds, $"{e.GetType().Name}: {e.Message}");
        }
        int now = Interlocked.Increment(ref done);
        lock (gate)
        {
            if (now % 10 == 0 || now == count)
                Console.WriteLine($"  {now,4}/{count}  ({clock.Elapsed.TotalSeconds:0}s)");
        }
    });
    clock.Stop();

    var settings = new Gen.IslandReportSettings(first, count, scale, clock.Elapsed.TotalSeconds);
    string root = Path.GetDirectoryName(FindUp("Otherwild.sln") ?? Path.Combine(Directory.GetCurrentDirectory(), "x")) ?? ".";
    string folder = Path.Combine(root, "reports", $"island-{DateTime.Now:yyyyMMdd-HHmmss}");
    Directory.CreateDirectory(folder);
    string reportPath = Path.Combine(folder, "report.md");
    string csvPath = Path.Combine(folder, "seeds.csv");
    File.WriteAllText(reportPath, Gen.IslandReport.Markdown(results, settings));
    File.WriteAllText(csvPath, Gen.IslandReport.Csv(results));

    Console.WriteLine();
    Console.Write(Gen.IslandReport.ConsoleSummary(results));
    Console.WriteLine();
    Console.WriteLine($"Done in {clock.Elapsed.TotalSeconds:0}s.");
    Console.WriteLine($"Report: {reportPath}");
    Console.WriteLine($"Seeds:  {csvPath}");
}

static int RunDemo(string[] args, OwContent.ContentRegistry content)
{
    var invariant = System.Globalization.CultureInfo.InvariantCulture;
    string root = Path.GetDirectoryName(FindUp("Otherwild.sln") ?? Path.Combine(Directory.GetCurrentDirectory(), "x")) ?? ".";
    if (args.Length > 0 && args[0] == "compare")
    {
        if (args.Length != 3)
        {
            Console.Error.WriteLine("Usage: Otherwild.Runner demo compare <batch folder or runs.csv A> <B>");
            return 2;
        }
        string? a = RunsCsv(args[1]), b = RunsCsv(args[2]);
        if (a is null || b is null)
        {
            Console.Error.WriteLine($"No runs.csv at {(a is null ? args[1] : args[2])}.");
            return 2;
        }
        string text = DemoReport.Compare(File.ReadAllText(a), File.ReadAllText(b), args[1], args[2]);
        Directory.CreateDirectory(Path.Combine(root, "reports"));
        string comparePath = Path.Combine(root, "reports", $"compare-{DateTime.Now:yyyyMMdd-HHmmss}.md");
        File.WriteAllText(comparePath, text);
        Console.Write(text);
        Console.WriteLine();
        Console.WriteLine($"Compare: {comparePath}");
        return 0;
    }

    var settings = new DemoSettings();
    int jobs = Math.Max(1, Environment.ProcessorCount - 1);
    string? outFolder = null;
    string? characterFile = null;
    bool personalityGiven = false;
    for (int i = 0; i < args.Length; i++)
    {
        string option = args[i];
        string Next()
        {
            if (i + 1 >= args.Length)
                throw new ArgumentException($"{option} needs a value.");
            return args[++i];
        }
        switch (option)
        {
            case "--island":
                settings = settings with { IslandSeed = uint.Parse(Next(), invariant) };
                break;
            case "--scale":
                settings = settings with { Scale = double.Parse(Next(), System.Globalization.NumberStyles.Float, invariant) };
                break;
            case "--runs":
                settings = settings with { Runs = Math.Max(1, int.Parse(Next(), invariant)) };
                break;
            case "--personality":
            {
                personalityGiven = true;
                string name = Next();
                if (name == "mixed")
                    settings = settings with { Chosen = null };
                else
                    settings = settings with
                    {
                        Chosen = Personalities.Parse(name) ?? throw new ArgumentException(
                            $"Unknown personality '{name}'; use {string.Join(", ", Personalities.All.Select(p => p.Key()))} or mixed."),
                    };
                break;
            }
            case "--character":
                characterFile = Next();
                break;
            case "--random":
                settings = settings with { RandomCharacter = true };
                break;
            case "--difficulty":
            {
                string name = Next();
                settings = settings with
                {
                    Difficulty = Enum.TryParse(name, ignoreCase: true, out Otherwild.Sim.Campaigns.CampaignDifficulty d) && Enum.IsDefined(d)
                        ? d
                        : throw new ArgumentException($"Unknown difficulty '{name}'; use unlimited, easy, normal, hard or hardcore."),
                };
                break;
            }
            case "--days":
                settings = settings with { Days = Math.Max(1, int.Parse(Next(), invariant)) };
                break;
            case "--all-seeing":
                settings = settings with { AllSeeing = true };
                break;
            case "--jobs":
                jobs = Math.Max(1, int.Parse(Next(), invariant));
                break;
            case "--out":
                outFolder = Next();
                break;
            case "--start":
                settings = settings with { Start = Next() };
                break;
            case "--bot":
            {
                string name = Next();
                settings = settings with
                {
                    Bot = name switch
                    {
                        "survivor" => DemoBot.Survivor,
                        "wait" => DemoBot.Wait,
                        _ => throw new ArgumentException($"Unknown bot '{name}'; use survivor or wait."),
                    },
                };
                break;
            }
            case "--keep-saves":
                settings = settings with { KeepSaves = true };
                break;
            case "--all-events":
                settings = settings with { AllEvents = true };
                break;
            default:
                Console.Error.WriteLine($"Unknown option {option}. See the usage at the top of Program.cs, or the step instructions.");
                return 2;
        }
    }
    if (!personalityGiven && settings.Runs > 1)
        settings = settings with { Chosen = null }; // a batch takes each personality in turn unless one is named
    if (characterFile is not null && settings.RandomCharacter)
    {
        Console.Error.WriteLine("Give --character or --random, not both.");
        return 2;
    }
    if (characterFile is not null)
    {
        try
        {
            settings = settings with
            {
                Character = CharacterSpec.Parse(File.ReadAllText(characterFile), Otherwild.Sim.Actors.ItemCatalog.For(content)),
            };
        }
        catch (Exception e) when (e is FormatException or IOException)
        {
            Console.Error.WriteLine($"{characterFile}: {e.Message}");
            return 2;
        }
    }

    Console.WriteLine($"Demo: {settings.Runs} run(s) of up to {settings.Days} game day(s) on island seed {settings.IslandSeed} "
        + $"({settings.Scale.ToString("0.#", invariant)}%), bot {settings.Bot.ToString().ToLowerInvariant()}, personality {settings.PersonalityText}, "
        + $"character {settings.CharacterText}, {settings.Difficulty.ToString().ToLowerInvariant()}{(settings.AllSeeing ? ", ALL-SEEING" : "")}, "
        + $"{Math.Min(jobs, settings.Runs)} at a time");
    var clock = System.Diagnostics.Stopwatch.StartNew();
    var world = Gen.IslandWorld.Generate(new Gen.IslandParams { Seed = settings.IslandSeed, Scale = settings.Scale });
    Console.WriteLine($"  island generated in {clock.Elapsed.TotalSeconds:0.0}s");
    if (!world.Works.Sites.Any(s => s.Kind == "yard"))
        Console.WriteLine("  note: this island has no coastal service yard, so there's no radio to repair and no debug extraction");

    string folder = outFolder ?? Path.Combine(root, "reports", $"demo-{DateTime.Now:yyyyMMdd-HHmmss}");
    Directory.CreateDirectory(folder);
    DateTime started = DateTime.Now;
    var results = new DemoRunResult?[settings.Runs];
    var problems = new System.Collections.Concurrent.ConcurrentBag<string>();
    int done = 0;
    var gate = new object();
    var utf8 = new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
    Parallel.For(1, settings.Runs + 1, new ParallelOptions { MaxDegreeOfParallelism = jobs }, run =>
    {
        string runFolder = Path.Combine(folder, DemoReport.RunFolder(run));
        Directory.CreateDirectory(runFolder);
        StreamWriter Open(string name) => new(Path.Combine(runFolder, name), append: false, utf8) { NewLine = "\n" };
        try
        {
            DemoRunResult result;
            using (StreamWriter events = Open("events.jsonl"))
            using (StreamWriter decisions = Open("decisions.jsonl"))
            using (StreamWriter vitals = Open("vitals.csv"))
                result = DemoRun.Play(content, world, settings, run, new DemoRunOutput(events, decisions, vitals));
            File.WriteAllText(Path.Combine(runFolder, "summary.json"), result.ToJson() + "\n");
            if (result.Save is { } bytes)
                File.WriteAllBytes(Path.Combine(runFolder, "save.ows"), bytes);
            if (result.SaveProblem is { } why)
                problems.Add($"run {run}: the end state couldn't be saved ({why})");
            results[run - 1] = result with { Save = null };
            int now = Interlocked.Increment(ref done);
            lock (gate)
            {
                Console.WriteLine($"  run {run,3}: {result.Personality}, {result.OutcomeText} ({result.CauseOrRoute}) after "
                    + $"{result.HoursSurvived.ToString("0.#", invariant)} game hours, {result.WallSeconds.ToString("0.0", invariant)}s "
                    + $"[{now}/{settings.Runs}]");
            }
        }
        catch (Exception e)
        {
            File.WriteAllText(Path.Combine(runFolder, "error.txt"), e.ToString() + "\n");
            problems.Add($"run {run} failed: {e.GetType().Name}: {e.Message}");
            lock (gate)
                Console.WriteLine($"  run {run,3}: FAILED: {e.GetType().Name}: {e.Message}");
        }
    });
    clock.Stop();

    var finished = results.Where(r => r is not null).Select(r => r!).ToList();
    var info = new DemoBatchInfo(settings, "Crosswake Island", started, clock.Elapsed.TotalSeconds, problems.OrderBy(p => p, StringComparer.Ordinal).ToList());
    string reportPath = Path.Combine(folder, "report.md");
    string csvPath = Path.Combine(folder, "runs.csv");
    File.WriteAllText(reportPath, DemoReport.Markdown(finished, info));
    File.WriteAllText(csvPath, DemoReport.Csv(finished));

    Console.WriteLine();
    Console.Write(DemoReport.ConsoleSummary(finished));
    Console.WriteLine();
    Console.WriteLine($"Done in {clock.Elapsed.TotalSeconds:0}s.");
    Console.WriteLine($"Report: {reportPath}");
    Console.WriteLine($"Runs:   {csvPath}");
    return problems.IsEmpty ? 0 : 1;
}

// A batch folder's runs.csv, or the file itself; null if there's none.
static int RunFixture(string[] args, OwContent.ContentRegistry content)
{
    string root = Path.GetDirectoryName(FindUp("Otherwild.sln") ?? Path.Combine(Directory.GetCurrentDirectory(), "x")) ?? ".";
    string path = args.Length == 2 && args[0] == "--out"
        ? args[1]
        : Path.Combine(root, "src", "Otherwild.Sim.Tests", "Fixtures", SaveFixtures.ExpeditionV1File);
    if (args.Length != 0 && args.Length != 2)
    {
        Console.Error.WriteLine("Usage: Otherwild.Runner fixture [--out <file>]");
        return 2;
    }
    Console.WriteLine("Generating Crosswake Island (the default island, 100%)...");
    var world = Gen.IslandWorld.Generate(new Gen.IslandParams());
    WorldSession session = SaveFixtures.PlayExpeditionV1(content, world, new Gen.IslandChunker(world));
    Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
    File.WriteAllBytes(path, ExpeditionSnapshot.Save(session));
    Console.WriteLine($"Wrote {path}: {ExpeditionSnapshot.Format}, content {content.Fingerprint}, tick {session.Surface.CurrentTick}.");
    Console.WriteLine("Commit it (git add -A); it's the v1 save that step 2.14 migrates.");
    return 0;
}

static string? RunsCsv(string path)
{
    if (File.Exists(path))
        return path;
    string inside = Path.Combine(path, "runs.csv");
    return File.Exists(inside) ? inside : null;
}

static int RunContent(string[] args)
{
    if (args.Length > 0 && args[0] == "mods")
        return RunContentMods(args.Skip(1).ToArray());
    if (args.Length == 0 || args[0] != "validate")
    {
        Console.Error.WriteLine("Usage: Otherwild.Runner content validate [--path <packs folder or pack folder>] [--runtime]");
        return 2;
    }
    string? path = null;
    bool runtime = false;
    for (int i = 1; i < args.Length; i++)
    {
        if (args[i] == "--path" && i + 1 < args.Length)
            path = args[++i];
        else if (args[i] == "--runtime")
            runtime = true;
        else
        {
            Console.Error.WriteLine($"Unknown option {args[i]}. Usage: content validate [--path <folder>] [--runtime]");
            return 2;
        }
    }
    path ??= FindUpDirectory(Path.Combine("content", "packs"));
    if (path is null || !Directory.Exists(path))
    {
        Console.Error.WriteLine(path is null
            ? "Could not find content/packs above the program folder; pass --path."
            : $"No folder at {path}.");
        return 2;
    }

    // The sim's handlers (the item mechanics it has, and the P5 contracts) and the game version, as the game loads it.
    var options = Otherwild.Sim.ContentIntegration.SimContent.Options(runtime ? OwContent.ContentMode.Runtime : OwContent.ContentMode.Authoring);
    var source = new OwContent.FileSystemContentSource(path);
    Console.WriteLine($"Otherwild content validate | {source.Description} | {(runtime ? "runtime" : "authoring")} mode | game {SimInfo.Version}");
    Console.WriteLine();

    OwContent.ContentLoadResult result = OwContent.ContentLoader.LoadFrom(source, options);
    foreach (OwContent.ContentDiagnostic d in result.Diagnostics)
        Console.WriteLine(d);
    if (result.Diagnostics.Count > 0)
        Console.WriteLine();

    int errors = result.Diagnostics.Count(d => d.Severity == OwContent.ContentSeverity.Error);
    int warnings = result.Diagnostics.Count(d => d.Severity == OwContent.ContentSeverity.Warning);
    int notes = result.Diagnostics.Count(d => d.Severity == OwContent.ContentSeverity.Note);
    if (result.Registry is { } registry)
    {
        Console.WriteLine($"Packs, in load order: {string.Join(", ", registry.Packs.Select(p => $"{p.Id} {p.Version}"))}");
        var kinds = OwContent.ContentKinds.All
            .Select(k => (kind: k, count: registry.Definitions.Count(x => x.Kind == k)))
            .Where(t => t.count > 0)
            .Select(t => $"{t.count} {OwContent.ContentKinds.Label(t.kind)}");
        Console.WriteLine($"Definitions: {registry.Count} ({string.Join(", ", kinds)})");
        Console.WriteLine($"Not runtime-ready: {registry.NotRuntimeReady.Count}");
        Console.WriteLine($"Fingerprint: {registry.Fingerprint}");
    }
    Console.WriteLine($"Result: {(result.Succeeded ? "OK" : "FAILED")}, {errors} error(s), {warnings} warning(s), {notes} note(s)");
    return result.Succeeded ? 0 : 1;
}

static int RunContentMods(string[] args)
{
    const string usage = "Usage: Otherwild.Runner content mods [--packs <folder>] [--mods <folder>] [--order <load_order.yaml> | --enable <id,id,...>]";
    string? packs = null, mods = null, orderFile = null, enable = null;
    for (int i = 0; i < args.Length; i++)
    {
        if (args[i] == "--packs" && i + 1 < args.Length)
            packs = args[++i];
        else if (args[i] == "--mods" && i + 1 < args.Length)
            mods = args[++i];
        else if (args[i] == "--order" && i + 1 < args.Length)
            orderFile = args[++i];
        else if (args[i] == "--enable" && i + 1 < args.Length)
            enable = args[++i];
        else
        {
            Console.Error.WriteLine($"Unknown option {args[i]}. {usage}");
            return 2;
        }
    }
    if (orderFile is not null && enable is not null)
    {
        Console.Error.WriteLine($"Give --order or --enable, not both. {usage}");
        return 2;
    }
    packs ??= FindUpDirectory(Path.Combine("content", "packs"));
    if (packs is null || !Directory.Exists(packs))
    {
        Console.Error.WriteLine(packs is null ? "Could not find content/packs above the program folder; pass --packs." : $"No folder at {packs}.");
        return 2;
    }
    mods ??= FindUpDirectory(Path.Combine("content", "mods"));
    var folders = new List<OwContent.PackFolder> { new("built-in", new OwContent.FileSystemContentSource(packs), BuiltIn: true) };
    if (mods is not null && Directory.Exists(mods))
        folders.Add(new OwContent.PackFolder("mods", new OwContent.FileSystemContentSource(mods)));

    OwContent.LoadOrder order = Otherwild.Sim.ContentIntegration.SimContent.DefaultOrder;
    if (enable is not null)
        order = new OwContent.LoadOrder(enable.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
    else if (orderFile is not null)
    {
        if (!File.Exists(orderFile))
        {
            Console.Error.WriteLine($"No file at {orderFile}.");
            return 2;
        }
        OwContent.LoadOrder? read = OwContent.LoadOrder.Read(File.ReadAllBytes(orderFile), Path.GetFileName(orderFile), out var problems);
        foreach (OwContent.ContentDiagnostic d in problems)
            Console.WriteLine(d);
        if (read is null)
        {
            Console.Error.WriteLine($"{orderFile} can't be read (above).");
            return 2;
        }
        order = read;
    }

    Console.WriteLine($"Otherwild content mods | built-in {packs} | mods {(folders.Count > 1 ? mods : "(none)")} | game {SimInfo.Version}");
    Console.WriteLine();
    OwContent.ModLoadReport report = Otherwild.Sim.ContentIntegration.SimContent.LoadModSet(folders, order);
    Console.Write(OwContent.ModReportText.Write(report));
    return report.Succeeded ? 0 : 1;
}

// Loads content/packs above the program folder and checks its items are ready for the sim: every session is made
// from the registry. Null (with the reasons printed) if there's no content/packs or it doesn't load.
static OwContent.ContentRegistry? LoadContent()
{
    string? path = FindUpDirectory(Path.Combine("content", "packs"));
    if (path is null)
    {
        Console.Error.WriteLine("Could not find content/packs above the program folder: the sim's items come from it.");
        return null;
    }
    OwContent.ContentLoadResult result = Otherwild.Sim.ContentIntegration.SimContent.LoadForPlay(new OwContent.FileSystemContentSource(path));
    if (result.Succeeded && result.Registry is { } registry)
    {
        try
        {
            _ = Otherwild.Sim.Actors.ItemCatalog.For(registry); // what every session builds its items from
            return registry;
        }
        catch (InvalidOperationException e)
        {
            Console.Error.WriteLine(e.Message);
            return null;
        }
    }
    foreach (OwContent.ContentDiagnostic d in result.Diagnostics.Where(d => d.Severity == OwContent.ContentSeverity.Error))
        Console.Error.WriteLine(d);
    Console.Error.WriteLine($"{path} didn't load; run 'content validate' for the details.");
    return null;
}

static string? FindUpDirectory(string relativePath)
{
    for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
    {
        string candidate = Path.Combine(dir.FullName, relativePath);
        if (Directory.Exists(candidate))
            return candidate;
    }
    return null;
}

static string? FindUp(string relativePath)
{
    for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
    {
        string candidate = Path.Combine(dir.FullName, relativePath);
        if (File.Exists(candidate))
            return candidate;
    }
    return null;
}
