using System.Collections;
using System.Collections.Concurrent;
using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Json.Nodes;
using Otherwild.Content;
using Otherwild.Sim.Actors;
using Otherwild.Sim.Events;
using Otherwild.Sim.World;

namespace Otherwild.Sim.DemoMode;

/// <summary>
/// The run's line formats: a committed event as one line of JSON (events.jsonl) and the hourly vitals (vitals.csv).
/// </summary>
public static class DemoLog
{
    private static readonly ConcurrentDictionary<Type, PropertyInfo[]> Fields = new();

    /// <summary>
    /// An event as one JSON line: its ID, revision, tick, type, actor, subjects and cause (the ledger's envelope), and its
    /// payload's own fields under <c>data</c>: numbers, words and names as they are; actors and items as their instance
    /// references; a content definition, a room, a source or a device by its ID; an action as its record text.
    /// </summary>
    public static string EventLine(SimEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);
        var data = new JsonObject();
        foreach (PropertyInfo p in Fields.GetOrAdd(e.Payload.GetType(), Readable))
        {
            if (Value(p.GetValue(e.Payload)) is { } value)
                data[Camel(p.Name)] = value;
        }
        var o = new JsonObject
        {
            ["id"] = e.EventId,
            ["rev"] = e.WorldRevision,
            ["tick"] = e.Tick,
            ["type"] = e.Type,
            ["actor"] = e.Actor,
            ["subjects"] = new JsonArray(e.Subjects.Select(s => (JsonNode?)JsonValue.Create(s)).ToArray()),
            ["cause"] = e.Cause,
            ["data"] = data,
        };
        return o.ToJsonString();
    }

    private static PropertyInfo[] Readable(Type type) =>
        type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.GetIndexParameters().Length == 0 && p.Name is not ("Type" or "Who"))
            .OrderBy(p => p.MetadataToken)
            .ToArray();

    private static string Camel(string name) => name.Length == 0 ? name : char.ToLowerInvariant(name[0]) + name[1..];

    /// <summary>A field's value for the log, or null to leave it out.</summary>
    private static JsonNode? Value(object? value, int depth = 0) => value switch
    {
        null => null,
        string s => s,
        bool b => b,
        int i => i,
        long l => l,
        short sh => sh,
        byte u8 => u8,
        double d => Math.Round(d, 3),
        Enum en => en.ToString(),
        ContentId id => id.Value,
        TilePos t => $"{t.X},{t.Y}",
        Actor a => SimEventPayload.ActorRef(a),
        Item item => $"{SimEventPayload.ItemRef(item)} {item.Kind.Value}",
        ActorAction action => action.ToString(),
        IEnumerable list when depth == 0 => new JsonArray(list.Cast<object?>().Select(x => Value(x, 1)).ToArray()),
        _ => Short(value),
    };

    /// <summary>Anything else by its ID or name if it has one, else its own text when it's a small record, else its type.</summary>
    private static string Short(object value)
    {
        Type type = value.GetType();
        foreach (string name in new[] { "Id", "Name" })
        {
            if (type.GetProperty(name, BindingFlags.Public | BindingFlags.Instance) is { } p && p.GetIndexParameters().Length == 0
                && p.GetValue(value) is { } v)
                return Convert.ToString(v, CultureInfo.InvariantCulture) ?? type.Name;
        }
        string text = value.ToString() ?? type.Name;
        return text.Length <= 200 ? text : type.Name;
    }

    /// <summary>The vitals file's header.</summary>
    public const string VitalsHeader =
        "hour,clock,x,y,hunger_kcal,thirst_ml,fatigue_min,stamina,chill,wet,sickness,pain_stage,yellow_wounds,red_wounds,bleeding,asleep,carried_g,light_percent,rain_percent,fog_percent,wind,goal";

    /// <summary>One game hour's vitals: needs, health, where, what's carried, light and weather, and the goal it's on.</summary>
    public static string VitalsRow(int hour, Simulation sim, Actor survivor, string? goal)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(survivor);
        var c = CultureInfo.InvariantCulture;
        var (ox, oy) = sim.IslandOrigin;
        Needs? n = survivor.Needs;
        long now = sim.CurrentTick;
        int yellow = 0, red = 0;
        foreach (Injuries.BodySection section in Enum.GetValues<Injuries.BodySection>())
        {
            var severity = survivor.Health[section].Severity;
            if (severity == Injuries.Severity.Yellow)
                yellow++;
            else if (severity == Injuries.Severity.Red)
                red++;
        }
        var w = sim.Weather.Settings;
        var row = new StringBuilder();
        row.Append(hour.ToString(c)).Append(',')
            .Append(SurvivorBot.ClockText(sim, now)).Append(',')
            .Append((ox + survivor.Position.X).ToString(c)).Append(',')
            .Append((oy + survivor.Position.Y).ToString(c)).Append(',')
            .Append((n?.HungerKcal ?? 0).ToString(c)).Append(',')
            .Append((n?.ThirstMl ?? 0).ToString(c)).Append(',')
            .Append((n?.Fatigue ?? 0).ToString(c)).Append(',')
            .Append((n?.Stamina ?? 0).ToString(c)).Append(',')
            .Append((n?.Chill ?? 0).ToString(c)).Append(',')
            .Append((n?.Wet ?? 0).ToString(c)).Append(',')
            .Append((n?.Sickness(now) ?? 0).ToString(c)).Append(',')
            .Append(sim.NeedStage(survivor, NeedKind.Pain).ToString(c)).Append(',')
            .Append(yellow.ToString(c)).Append(',')
            .Append(red.ToString(c)).Append(',')
            .Append(survivor.Health.BleedingWounds.ToString(c)).Append(',')
            .Append(n is { Asleep: true } ? '1' : '0').Append(',')
            .Append(survivor.Inventory.Grams.ToString(c)).Append(',')
            .Append(sim.AmbientLightPercent.ToString(c)).Append(',')
            .Append(w.RainPercent.ToString(c)).Append(',')
            .Append(w.FogPercent.ToString(c)).Append(',')
            .Append(w.WindSpeed.ToString(c)).Append(',')
            .Append(Csv(goal ?? (survivor.IsGone ? "gone" : "")));
        return row.ToString();
    }

    private static readonly char[] CsvSpecials = [',', '"', '\n', '\r'];

    /// <summary>A CSV field: quoted when it holds a comma, a quote or a line break.</summary>
    public static string Csv(string text) =>
        text.IndexOfAny(CsvSpecials) < 0 ? text : "\"" + text.Replace("\"", "\"\"") + "\"";

    /// <summary>One CSV line split into fields (quotes understood).</summary>
    public static List<string> SplitCsv(string line)
    {
        var fields = new List<string>();
        var field = new StringBuilder();
        bool quoted = false;
        for (int i = 0; i < line.Length; i++)
        {
            char ch = line[i];
            if (quoted)
            {
                if (ch == '"' && i + 1 < line.Length && line[i + 1] == '"')
                {
                    field.Append('"');
                    i++;
                }
                else if (ch == '"')
                    quoted = false;
                else
                    field.Append(ch);
            }
            else if (ch == '"')
                quoted = true;
            else if (ch == ',')
            {
                fields.Add(field.ToString());
                field.Clear();
            }
            else
                field.Append(ch);
        }
        fields.Add(field.ToString());
        return fields;
    }
}
