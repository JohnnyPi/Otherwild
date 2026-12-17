using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Nodes;
using Otherwild.Content;

namespace Otherwild.Sim.Snapshots;

/// <summary>
/// Old content IDs in a saved document, put right (step 2.5): every string that is exactly an aliased ID
/// (<see cref="ContentRegistry.Aliases"/>, <c>otherwild:RCP-006</c>) becomes the ID it has now
/// (<c>otherwild:split-coconut</c>). A save names content only by full IDs, and only as string values, never as keys, so
/// nothing else can match. Step 2.14's migrations use it; the snapshot's strict fingerprint check still refuses a save
/// made with other content, so <see cref="ExpeditionSnapshot.Restore"/> doesn't.
/// </summary>
public static class SaveAliases
{
    /// <summary>Rewrites the document in place and returns how many values it changed.</summary>
    public static int Apply(JsonNode? root, IReadOnlyDictionary<ContentId, ContentId> aliases)
    {
        ArgumentNullException.ThrowIfNull(aliases);
        if (root is null || aliases.Count == 0)
            return 0;
        var byText = aliases.ToDictionary(a => a.Key.Value, a => a.Value.Value, StringComparer.Ordinal);
        return Walk(root, byText);
    }

    /// <summary>The save's own document, rewritten with the content's aliases; how many values changed.</summary>
    public static int Apply(ExpeditionSave save, ContentRegistry content)
    {
        ArgumentNullException.ThrowIfNull(save);
        ArgumentNullException.ThrowIfNull(content);
        return Apply(save.Document, content.Aliases);
    }

    private static int Walk(JsonNode node, Dictionary<string, string> byText)
    {
        int renamed = 0;
        if (node is JsonObject obj)
        {
            foreach (string key in obj.Select(p => p.Key).ToList())
            {
                if (obj[key] is not { } child)
                    continue;
                if (Renamed(child, byText, out string? now))
                {
                    obj[key] = now;
                    renamed++;
                }
                else
                    renamed += Walk(child, byText);
            }
        }
        else if (node is JsonArray array)
        {
            for (int i = 0; i < array.Count; i++)
            {
                if (array[i] is not { } child)
                    continue;
                if (Renamed(child, byText, out string? now))
                {
                    array[i] = now;
                    renamed++;
                }
                else
                    renamed += Walk(child, byText);
            }
        }
        return renamed;
    }

    private static bool Renamed(JsonNode node, Dictionary<string, string> byText, [NotNullWhen(true)] out string? now)
    {
        now = null;
        return node is JsonValue value && value.TryGetValue(out string? text) && byText.TryGetValue(text, out now);
    }
}
