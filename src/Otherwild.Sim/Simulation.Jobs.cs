using System.Text.Json.Nodes;
using Otherwild.Content;
using Otherwild.Sim.Actors;
using Otherwild.Sim.ContentIntegration;
using Otherwild.Sim.Core;
using Otherwild.Sim.Events;
using Otherwild.Sim.World;
using Otherwild.Sim.World.Generation;
using static Otherwild.Sim.Snapshots.SnapshotJson;

namespace Otherwild.Sim;

/// <summary>
/// Timed jobs at stations (P5b-2): cooking and boiling at a burning fire pit, salvage and electrical work at the
/// coastal service yard's benches. Starting one uses up its inputs (and any safe water it needs) and leaves its tools
/// with it; for boiling, the container of water goes with it too. It works on the world clock, whoever stays: a bench
/// job by time alone, a pit job only while the pit's fire burns. Done, what it made waits at the station with the
/// tools, for anyone to collect. Cancelled before then, everything comes back, the inputs as new items of their
/// kinds and the water poured back where it fits. One job at a time at each station. Start, completion and
/// cancelling each settle once under the job's ID.
/// </summary>
public sealed partial class Simulation
{
    /// <summary>The handler of a recipe that boils the water in a container the worker chooses.</summary>
    public const string BoilHandler = "process.boil";

    /// <summary>The handler of a recipe that repairs a piece of gear the worker chooses, one band up (P5c).</summary>
    public const string RepairHandler = "process.repair";

    /// <summary>Every job at a station, by the station's key.</summary>
    private readonly SortedDictionary<string, StationJob> _jobs = new(StringComparer.Ordinal);

    private IReadOnlyList<RecipeDefinition>? _stationRecipes;

    /// <summary>Someone started a job at a station.</summary>
    public event Action<Actor, StationJob>? JobStarted;

    /// <summary>A job finished: what it made waits at its station.</summary>
    public event Action<StationJob>? JobCompleted;

    /// <summary>Someone took a finished job's output and tools: what it made, and whether some went on the ground.</summary>
    public event Action<Actor, StationJob, IReadOnlyList<GatheredYield>, bool>? JobCollected;

    /// <summary>Someone stopped a job before it was done and took everything back; whether some went on the ground.</summary>
    public event Action<Actor, StationJob, bool>? JobCancelled;

    /// <summary>Every job at a station, in station order.</summary>
    public IEnumerable<StationJob> Jobs => _jobs.Values;

    /// <summary>The job at a station, or null.</summary>
    public StationJob? JobAt(string station) => _jobs.TryGetValue(station, out StationJob? job) ? job : null;

    /// <summary>The job at a fire pit, or null.</summary>
    public StationJob? JobAt(FirePit pit) => JobAt(PitStation(pit));

    /// <summary>A fire pit's station key: <c>pit:&lt;x&gt;:&lt;y&gt;</c>.</summary>
    public static string PitStation(FirePit pit)
    {
        ArgumentNullException.ThrowIfNull(pit);
        return $"pit:{pit.X}:{pit.Y}";
    }

    /// <summary>A bench room's station key: <c>room:&lt;id&gt;</c>.</summary>
    public static string RoomStation(IndexedRoom room)
    {
        ArgumentNullException.ThrowIfNull(room);
        return $"room:{room.Id}";
    }

    /// <summary>The recipes worked at stations, in ID order: the runtime-ready transforms, boils and repairs at any station but your hands.</summary>
    public IReadOnlyList<RecipeDefinition> StationRecipes => _stationRecipes ??= Session.Content.All<RecipeDefinition>()
        .Where(r => r.Station != HandStation && (r.Handler == TransformHandler || r.Handler == BoilHandler || r.Handler == RepairHandler)
            && Session.Content.IsRuntimeReady(r.Id))
        .OrderBy(r => r.Id.Value, StringComparer.Ordinal)
        .ToList();

    /// <summary>The recipes worked at one kind of station, in ID order.</summary>
    public IEnumerable<RecipeDefinition> RecipesAt(ContentId station) => StationRecipes.Where(r => r.Station == station);

    /// <summary>
    /// The stations an actor can work at now: each fire pit on their tile or beside it (from the ground), and the
    /// bench of the room they stand in.
    /// </summary>
    public IReadOnlyList<StationPlace> StationsWithinReach(Actor actor)
    {
        ArgumentNullException.ThrowIfNull(actor);
        var places = new List<StationPlace>();
        if (!actor.OnDeck)
        {
            for (int dy = -1; dy <= 1; dy++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (PitAt(new TilePos(actor.Position.X + dx, actor.Position.Y + dy)) is { } pit)
                        places.Add(new StationPlace(StationRules.Cook, PitStation(pit), "the fire pit", pit, null));
                }
            }
        }
        if (RoomAt(actor.Position) is { } room && StationRules.BenchIn(room) is { } bench)
            places.Add(new StationPlace(bench, RoomStation(room), $"the {room.Name.ToLowerInvariant()}", null, room));
        return places;
    }

    /// <summary>The station with this key, if the actor can work at it now.</summary>
    public StationPlace? StationWithinReach(Actor actor, string station) =>
        StationsWithinReach(actor).FirstOrDefault(s => s.Key == station);

    /// <summary>Whether a job's station is a fire pit with a fire burning in it now.</summary>
    private bool PitBurning(string station) =>
        TryPitOf(station, out FirePit? pit) && TileOf(pit!) is { } p && FireAt(p) is not null;

    private bool TryPitOf(string station, out FirePit? pit)
    {
        pit = null;
        if (!station.StartsWith("pit:", StringComparison.Ordinal))
            return false;
        string[] parts = station.Split(':');
        return parts.Length == 3 && long.TryParse(parts[1], out long x) && long.TryParse(parts[2], out long y)
            && _pits.TryGetValue((x, y), out pit);
    }

    /// <summary>The safe water an actor carries, ml: what's in their water bottles and canteens that isn't untreated.</summary>
    public int SafeWaterCarried(Actor actor)
    {
        ArgumentNullException.ThrowIfNull(actor);
        return actor.Inventory.All.Where(SafeWater).Sum(i => i.Amount);
    }

    private static bool SafeWater(Item item) => item.Def.Has(ItemHandlers.Refill) && !item.Unsafe && item.Amount > 0;

    private static bool UntreatedWater(Item item) => item.Def.Has(ItemHandlers.Refill) && item.Unsafe && item.Amount > 0;

    /// <summary>
    /// The water a recipe could take from what an actor carries, ml (step 2.3): safe water only, or for a recipe that takes
    /// any water (<see cref="RecipeDefinition.Water"/>), untreated water too.
    /// </summary>
    public int WaterCarriedFor(Actor actor, RecipeDefinition recipe)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(recipe);
        return recipe.TakesAnyWater
            ? actor.Inventory.All.Where(i => SafeWater(i) || UntreatedWater(i)).Sum(i => i.Amount)
            : SafeWaterCarried(actor);
    }

    /// <summary>Why an actor hasn't the water a recipe takes, or null if they have it (or it takes none).</summary>
    private string? RecipeWaterRefusal(Actor actor, RecipeDefinition recipe)
    {
        if (recipe.SafeWaterMl <= 0 || WaterCarriedFor(actor, recipe) >= recipe.SafeWaterMl)
            return null;
        return recipe.TakesAnyWater
            ? $"you need {recipe.SafeWaterMl} ml of water"
            : $"you need {recipe.SafeWaterMl} ml of safe water: boil some, or treat it";
    }

    /// <summary>The carried container whose water a boil would take: this one if given, or the first holding untreated water.</summary>
    public static Item? WaterToBoil(Actor actor, int? itemId = null)
    {
        ArgumentNullException.ThrowIfNull(actor);
        static bool Boilable(Item i) => i.Def.Has(ItemHandlers.Refill) && i.Unsafe && i.Amount > 0;
        if (itemId is int id)
            return actor.Inventory.Find(id) is { } chosen && Boilable(chosen) ? chosen : null;
        return actor.Inventory.All.FirstOrDefault(Boilable);
    }

    /// <summary>
    /// The carried gear a repair would take: this one if given, or the first that one of the recipe's targets names, has
    /// a condition and needs it (not good already).
    /// </summary>
    public static Item? GearToRepair(Actor actor, RecipeDefinition recipe, int? itemId = null)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(recipe);
        bool Repairable(Item i) => recipe.Targets.Any(t => t.Item == i.Kind) && i.HasCondition && ConditionRules.RepairTo(i.Condition, i.Broken) is not null;
        if (itemId is int id)
            return actor.Inventory.Find(id) is { } chosen && Repairable(chosen) ? chosen : null;
        return actor.Inventory.All.FirstOrDefault(Repairable);
    }

    /// <summary>Why an actor couldn't start a recipe at a station now, or null if they could. <paramref name="itemId"/>: the water to boil, or the gear to repair.</summary>
    public string? JobRefusal(Actor actor, RecipeDefinition recipe, string station, int? itemId = null)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(recipe);
        ArgumentNullException.ThrowIfNull(station);
        if (!HasHands(actor))
            return "it can't do that";
        if (!StationRecipes.Contains(recipe))
            return recipe.Station == HandStation ? "that's worked in your hands, not at a station" : $"you don't know how to {recipe.Name.ToLowerInvariant()} yet";
        if (StationWithinReach(actor, station) is not { } place)
            return "you can't reach that from here";
        if (place.Kind != recipe.Station)
            return $"that isn't worked at {place.Name}";
        if (recipe.Power != "none")
            return "that needs power";
        if (JobAt(station) is { } busy)
            return busy.Done ? $"{busy.Recipe.Name} is waiting at {place.Name}: take it first" : $"{place.Name} is in use ({busy.Recipe.Name})";
        if (Session.IsProcessed(StationJob.JobId(station, CurrentTick) + "/started"))
            return $"{place.Name} has only just been used";
        if (recipe.Heat != "none" && !PitBurning(station))
            return "the fire isn't lit";
        if (ToolsRefusal(actor, recipe.Tools) is { } tools)
            return tools;
        foreach (ItemQuantity input in recipe.Inputs)
            if (actor.Inventory.Count(input.Item) < input.Quantity)
                return $"you need {Quantity(input.Item, input.Quantity)}";
        if (RecipeWaterRefusal(actor, recipe) is { } water)
            return water;
        if (recipe.Handler == BoilHandler && WaterToBoil(actor, itemId) is null)
            return itemId is null ? "you have no untreated water to boil" : "there's no untreated water in that";
        if (recipe.Handler == RepairHandler && GearToRepair(actor, recipe, itemId) is null)
        {
            if (itemId is int id && actor.Inventory.Find(id) is { } chosen && recipe.Targets.Any(t => t.Item == chosen.Kind) && chosen.HasCondition)
                return $"the {chosen.Def.Name} is in good condition: it doesn't need repair";
            return itemId is null ? "you have nothing this repairs that needs it" : "that isn't something this repairs";
        }
        return null;
    }

    /// <summary>Starts a recipe at a station: inputs and water used up, tools (and the water to boil) left with the job.</summary>
    private int StartJob(Actor actor, ContentId recipeId, string station, int? itemId)
    {
        if (!Session.Content.TryGet(recipeId, out RecipeDefinition? recipe) || recipe is null)
            return Refuse(actor, "there's no such recipe");
        if (JobRefusal(actor, recipe, station, itemId) is { } why)
            return Refuse(actor, why);

        // the tools are tried first: worn ones may fail or break, and then nothing is taken
        foreach (ItemQuantity tool in recipe.Tools)
            if (UsableTool(actor, tool.Item) is { } gear && GearRefusal(actor, gear) is { } failed)
                return Refuse(actor, failed);

        Item? repairing = recipe.Handler == RepairHandler ? GearToRepair(actor, recipe, itemId) : null;
        long need = ProcessTicks(actor, recipe);
        if (repairing is not null)
            need = Math.Max(1, need * ConditionRules.RepairTimePercent(repairing.Condition, repairing.Broken) / 100);
        var job = new StationJob(station, recipe, actor.Id, CurrentTick, need);
        foreach (ItemQuantity input in recipe.Inputs)
            for (int k = 0; k < input.Quantity; k++)
                actor.Inventory.Use(input.Item);
        foreach (ItemQuantity tool in recipe.Tools)
            job.Tools.AddRange(TakeCarried(actor, tool.Item, tool.Quantity));
        foreach (Item tool in job.Tools)
            PutOut(actor, tool);
        if (recipe.Handler == BoilHandler)
        {
            Item water = WaterToBoil(actor, itemId)!;
            actor.Inventory.Remove(water);
            job.Target = water;
        }
        if (repairing is not null)
        {
            actor.Inventory.Remove(repairing);
            PutOut(actor, repairing);
            job.Target = repairing;
            job.RepairFrom = repairing.Band;
        }
        if (recipe.SafeWaterMl > 0)
        {
            (int drawn, int untreated) = DrawWater(actor, recipe);
            job.WaterMl = drawn;
            job.UntreatedWaterMl = untreated;
        }
        _jobs[station] = job;
        actor.LastMovedTick = CurrentTick;
        Session.CommitOnce(job.Id + "/started", () => Emit(new JobStartedPayload(actor, job)));
        return Math.Max(1, StationRules.StartTicks * NeedEffectsOf(actor).HandsPercent / 100);
    }

    /// <summary>
    /// Something handed over to a station job, out of the world while it's worked (step 1.1): a lit light in it goes out,
    /// switched off by whoever handed it over, and a flashlight in it takes its beam along. Nothing is left lit where it
    /// can't shine, and every lit item stays somewhere a save finds it.
    /// </summary>
    private void PutOut(Actor actor, Item item)
    {
        LetGoOf(actor, item);
        if (!item.SelfAndNested().Any(i => i.Lit))
            return;
        SyncItemLights(); // batteries run down to now first
        foreach (Item lit in item.SelfAndNested().Where(i => i.Lit).ToList())
        {
            lit.Lit = false;
            Emit(new ItemLightSwitchedPayload(actor, lit, false));
        }
        SyncItemLights();
    }

    /// <summary>Takes so many of a kind out of what an actor carries, as items of their own (a stack is split).</summary>
    private List<Item> TakeCarried(Actor actor, ContentId kind, int count)
    {
        var taken = new List<Item>();
        int left = count;
        foreach (Item item in actor.Inventory.All.Where(i => i.Kind == kind && !i.Broken && (!i.Def.Stacks || i.Amount > 0))
                     .OrderByDescending(i => i.ConditionTenths).ToList())
        {
            if (left <= 0)
                break;
            if (item.Def.Stacks && item.Amount > left)
            {
                item.Amount -= left;
                taken.Add(CreateItem(kind, left));
                left = 0;
                continue;
            }
            actor.Inventory.Remove(item);
            taken.Add(item);
            left -= item.Def.Stacks ? item.Amount : 1;
        }
        return taken;
    }

    /// <summary>
    /// Draws the water a recipe takes from an actor's bottles and canteens, first carried first (step 2.3): for a recipe
    /// that takes any water, the untreated water first, then safe; otherwise only safe. Returns how much it drew, and how
    /// much of that was untreated. A container drawn empty is no longer untreated: there's nothing left in it to be bad.
    /// </summary>
    private static (int Drawn, int Untreated) DrawWater(Actor actor, RecipeDefinition recipe)
    {
        int ml = recipe.SafeWaterMl, left = ml, untreated = 0;
        if (recipe.TakesAnyWater)
        {
            untreated = Draw(actor.Inventory.All.Where(UntreatedWater).ToList(), left);
            left -= untreated;
        }
        if (left > 0)
            left -= Draw(actor.Inventory.All.Where(SafeWater).ToList(), left);
        return (ml - left, untreated);

        static int Draw(List<Item> items, int want)
        {
            int got = 0;
            foreach (Item item in items)
            {
                int take = Math.Min(want - got, item.Amount);
                item.Amount -= take;
                got += take;
                if (item.Amount == 0)
                    item.Unsafe = false;
                if (got == want)
                    break;
            }
            return got;
        }
    }

    /// <summary>
    /// Pours a cancelled job's water back into an actor's bottles and canteens, where it fits; the rest is spilt. Safe water
    /// goes only where the water is safe (or there's none); untreated water only where it's untreated already, then into
    /// empty ones, which it makes untreated (step 2.3): untreated water never goes in with safe.
    /// </summary>
    private static void PourBackWater(Actor actor, int safeMl, int untreatedMl)
    {
        Pour(actor.Inventory.All.Where(i => i.Def.Has(ItemHandlers.Refill) && !i.Unsafe && i.Amount < i.Def.MaxAmount).ToList(), safeMl, untreated: false);
        var forUntreated = actor.Inventory.All.Where(i => i.Def.Has(ItemHandlers.Refill) && i.Unsafe && i.Amount < i.Def.MaxAmount)
            .Concat(actor.Inventory.All.Where(i => i.Def.Has(ItemHandlers.Refill) && !i.Unsafe && i.Amount == 0))
            .ToList();
        Pour(forUntreated, untreatedMl, untreated: true);

        static void Pour(List<Item> targets, int ml, bool untreated)
        {
            int left = ml;
            foreach (Item item in targets)
            {
                if (left == 0)
                    break;
                int put = Math.Min(left, item.Def.MaxAmount - item.Amount);
                if (put <= 0)
                    continue;
                item.Amount += put;
                if (untreated)
                    item.Unsafe = true;
                left -= put;
            }
        }
    }

    /// <summary>Gives an actor items, laying at their feet what they've no room for; true if any went on the ground.</summary>
    private bool HandOver(Actor actor, IEnumerable<Item> items)
    {
        bool dropped = false;
        foreach (Item item in items)
        {
            if (!GiveItem(actor, item))
            {
                PlaceItem(item, actor.Position, actor.OnDeck);
                dropped = true;
            }
        }
        return dropped;
    }

    /// <summary>Takes a finished job's output and tools (and the boiled water) from a station within reach.</summary>
    private int CollectJob(Actor actor, string station)
    {
        if (!HasHands(actor))
            return Refuse(actor, "it can't do that");
        if (StationWithinReach(actor, station) is null)
            return Refuse(actor, "you can't reach that from here");
        if (JobAt(station) is not { } job)
            return Refuse(actor, "there's nothing waiting there");
        if (!job.Done)
            return Refuse(actor, $"{job.Recipe.Name} isn't done yet");

        _jobs.Remove(station);
        var made = job.Recipe.Outputs.Concat(job.Recipe.Byproducts).Select(l => new GatheredYield(l.Item, l.Quantity)).ToList();
        var back = new List<Item>(job.Made);
        if (job.Target is { } target)
            back.Add(target);
        back.AddRange(job.Tools);
        bool dropped = HandOver(actor, back);
        actor.LastMovedTick = CurrentTick;
        Emit(new JobCollectedPayload(actor, job, made, dropped));
        return Math.Max(1, StationRules.CollectTicks * NeedEffectsOf(actor).HandsPercent / 100);
    }

    /// <summary>Stops a job before it's done: its inputs come back as new items, with its tools, water and container.</summary>
    private int CancelJob(Actor actor, string station)
    {
        if (!HasHands(actor))
            return Refuse(actor, "it can't do that");
        if (StationWithinReach(actor, station) is null)
            return Refuse(actor, "you can't reach that from here");
        if (JobAt(station) is not { } job)
            return Refuse(actor, "there's nothing being worked there");
        if (job.Done)
            return Refuse(actor, "it's done: take it instead");

        _jobs.Remove(station);
        var back = new List<Item>();
        foreach (ItemQuantity input in job.Recipe.Inputs)
            back.AddRange(MakeYield(new GatheredYield(input.Item, input.Quantity)));
        if (job.Target is { } target)
            back.Add(target); // still untreated, or unrepaired
        back.AddRange(job.Tools);
        bool dropped = HandOver(actor, back);
        if (job.WaterMl > 0)
            PourBackWater(actor, job.WaterMl - job.UntreatedWaterMl, job.UntreatedWaterMl);
        actor.LastMovedTick = CurrentTick;
        Session.CommitOnce(job.Id + "/cancelled", () => Emit(new JobCancelledPayload(actor, job, dropped)));
        return Math.Max(1, StationRules.CancelTicks * NeedEffectsOf(actor).HandsPercent / 100);
    }

    /// <summary>A fire step's heat for the pit jobs: each whose pit is burning works on by the step.</summary>
    private void HeatJobs()
    {
        if (_jobs.Count == 0)
            return;
        foreach (StationJob job in _jobs.Values)
        {
            if (!job.Done && job.NeedsHeat && PitBurning(job.Station))
                job.DoneTicks += FireRules.StepTicks;
        }
    }

    /// <summary>Bench jobs work on to now; any job with its work done finishes.</summary>
    private void AdvanceJobs()
    {
        if (_jobs.Count == 0)
            return;
        foreach (StationJob job in _jobs.Values)
        {
            if (job.Done)
                continue;
            if (!job.NeedsHeat && CurrentTick > job.LastTick)
                job.DoneTicks += CurrentTick - job.LastTick;
            job.LastTick = CurrentTick;
            if (job.DoneTicks >= job.NeedTicks)
                CompleteJob(job);
        }
    }

    /// <summary>A job's work is done: the water boils clean, or its outputs and byproducts are made, to wait at the station.</summary>
    private void CompleteJob(StationJob job)
    {
        job.Done = true;
        job.DoneTicks = job.NeedTicks;
        if (job.Boiling is { } water)
            water.Unsafe = false;
        if (job.Repairing is { } gear && ConditionRules.RepairTo(gear.Condition, gear.Broken) is int to)
        {
            gear.ConditionTenths = Math.Max(gear.ConditionTenths, to * 10);
            gear.Broken = false;
        }
        foreach (ItemQuantity line in job.Recipe.Outputs.Concat(job.Recipe.Byproducts))
            job.Made.AddRange(MakeYield(new GatheredYield(line.Item, line.Quantity)));
        foreach (Item tool in job.Tools)
            WearGear(null, tool, ConditionRules.ActionOf(tool.Kind));
        Session.CommitOnce(job.Id + "/completed", () =>
        {
            Emit(new JobCompletedPayload(job));
            if (job.Repairing is { } repaired)
                Emit(new ItemRepairedPayload(job, repaired, job.RepairFrom));
        });
    }

    // ---------- saving ----------

    private JsonArray SaveJobs() =>
        new(_jobs.Values.Select(j =>
        {
            var o = new JsonObject
            {
                ["station"] = j.Station,
                ["recipe"] = j.Recipe.Id.Value,
                ["worker"] = j.WorkerId,
                ["start"] = j.StartTick,
                ["need"] = j.NeedTicks,
                ["done"] = j.DoneTicks,
                ["last"] = j.LastTick,
                ["finished"] = j.Done,
                ["water"] = j.WaterMl,
                ["tools"] = new JsonArray(j.Tools.Select(i => (JsonNode?)WriteItem(i)).ToArray()),
                ["made"] = new JsonArray(j.Made.Select(i => (JsonNode?)WriteItem(i)).ToArray()),
            };
            if (j.Target is { } target)
                o["target"] = WriteItem(target);
            if (j.RepairFrom != ConditionBand.Good)
                o["repairFrom"] = j.RepairFrom.ToString();
            if (j.UntreatedWaterMl > 0) // step 2.3: only when there is some, so earlier saves read as they were
                o["untreatedWater"] = j.UntreatedWaterMl;
            return (JsonNode?)o;
        }).ToArray());

    /// <summary>Puts back the jobs at stations, after the pits (a save from before jobs existed has none).</summary>
    private void LoadJobs(JsonArray? jobs, HashSet<int> seen, int made)
    {
        _jobs.Clear();
        if (jobs is null)
            return;
        foreach (JsonNode? node in jobs)
        {
            JsonObject o = Obj(node, "a job");
            string station = Val<string>(o, "station");
            string recipeText = Val<string>(o, "recipe");
            if (!ContentId.TryParse(recipeText, out ContentId recipeId)
                || !Session.Content.TryGet(recipeId, out RecipeDefinition? recipe) || recipe is null || !StationRecipes.Contains(recipe))
                throw Bad($"the job at {station} works {recipeText}, which isn't a station recipe here");
            if (station.StartsWith("pit:", StringComparison.Ordinal))
            {
                if (!TryPitOf(station, out _) || recipe.Station != StationRules.Cook)
                    throw Bad($"the job at {station} has no fire pit to be worked at");
            }
            else if (station.StartsWith("room:", StringComparison.Ordinal))
            {
                if (_rooms is null || !int.TryParse(station.AsSpan(5), out int room) || room < 0 || room >= _rooms.Count
                    || StationRules.BenchIn(_rooms.Rooms[room]) != recipe.Station)
                    throw Bad($"the job at {station} has no bench to be worked at");
            }
            else
                throw Bad($"a job is at '{station}', which isn't a station");
            var job = new StationJob(station, recipe, Val<int>(o, "worker"), Val<long>(o, "start"), Val<long>(o, "need"))
            {
                DoneTicks = Val<long>(o, "done"),
                LastTick = Val<long>(o, "last"),
                Done = Val<bool>(o, "finished"),
                WaterMl = Val<int>(o, "water"),
                UntreatedWaterMl = Opt(o, "untreatedWater", 0),
            };
            if (job.DoneTicks < 0 || job.DoneTicks > job.NeedTicks || job.WaterMl < 0)
                throw Bad($"the job at {station} is {job.DoneTicks} of {job.NeedTicks} ticks done with {job.WaterMl} ml of water");
            if (job.UntreatedWaterMl < 0 || job.UntreatedWaterMl > job.WaterMl)
                throw Bad($"the job at {station} has {job.UntreatedWaterMl} ml of untreated water in its {job.WaterMl} ml");
            foreach (JsonNode? item in Arr(o, "tools"))
                job.Tools.Add(ReadItem(item, Catalog, seen, made));
            foreach (JsonNode? item in Arr(o, "made"))
                job.Made.Add(ReadItem(item, Catalog, seen, made));
            if ((o["target"] ?? o["boiling"]) is { } target) // "boiling": a save from P5b-2
                job.Target = ReadItem(target, Catalog, seen, made);
            if (o["repairFrom"] is not null)
                job.RepairFrom = EnumOf<ConditionBand>(o, "repairFrom");
            if ((recipe.Handler == BoilHandler || recipe.Handler == RepairHandler) != (job.Target is not null))
                throw Bad($"the job at {station} works {recipeText} {(job.Target is null ? "on nothing" : "on an item it doesn't take")}");
            if (!_jobs.TryAdd(station, job))
                throw Bad($"two jobs at {station}");
        }
    }

    /// <summary>The jobs, for the state hash: nothing is added while there are none, so runs without jobs keep their hashes.</summary>
    private void AddJobsTo(StateHasher hasher)
    {
        if (_jobs.Count == 0)
            return;
        hasher.Add(_jobs.Count);
        foreach (StationJob job in _jobs.Values)
        {
            hasher.Add(job.Station).Add(job.Recipe.Id.Value).Add(job.WorkerId).Add(job.StartTick).Add(job.NeedTicks)
                .Add(job.DoneTicks).Add(job.LastTick).Add(job.Done ? 1 : 0).Add(job.WaterMl).Add(job.Tools.Count).Add(job.Made.Count);
            foreach (Item item in job.Tools)
                AddItem(hasher, item);
            foreach (Item item in job.Made)
                AddItem(hasher, item);
            if (job.Target is { } target)
                AddItem(hasher, target);
            hasher.Add((int)job.RepairFrom);
            hasher.Add(job.UntreatedWaterMl);
        }
    }
}
