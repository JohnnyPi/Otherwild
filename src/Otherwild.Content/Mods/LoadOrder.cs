#nullable enable
using System.Text;

namespace Otherwild.Content;

/// <summary>
/// Which packs to load, and in what order (M0): a list of pack IDs. Packs that aren't listed are installed but not
/// loaded. Order matters when two packs override the same ID: the later one wins. A pack still always loads after its
/// dependencies, whatever the list says. Kept in <c>load_order.yaml</c> (<c>schema: otherwild.load-order/v1</c>), which the
/// game's Mods screen writes and the runner's <c>content mods</c> reads.
/// </summary>
public sealed class LoadOrder
{
    public const string Schema = "otherwild.load-order/v1";
    public const string FileName = "load_order.yaml";

    public LoadOrder(IEnumerable<string> enabled)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        Enabled = enabled.Where(seen.Add).ToList().AsReadOnly();
    }

    /// <summary>The packs to load, in the order asked for, each once.</summary>
    public IReadOnlyList<string> Enabled { get; }

    public bool IsEnabled(string id) => Enabled.Contains(id);

    /// <summary>The same order with <paramref name="id"/> added at the end (if it wasn't listed) or taken out.</summary>
    public LoadOrder WithEnabled(string id, bool enabled) =>
        enabled ? (IsEnabled(id) ? this : new LoadOrder(Enabled.Append(id))) : new LoadOrder(Enabled.Where(x => x != id));

    /// <summary>The same order with <paramref name="id"/> moved <paramref name="by"/> places (negative is earlier), within bounds.</summary>
    public LoadOrder Moved(string id, int by)
    {
        int from = Enabled.ToList().IndexOf(id);
        if (from < 0)
            return this;
        int to = Math.Clamp(from + by, 0, Enabled.Count - 1);
        if (to == from)
            return this;
        var list = Enabled.ToList();
        list.RemoveAt(from);
        list.Insert(to, id);
        return new LoadOrder(list);
    }

    public bool SameAs(LoadOrder other) => Enabled.SequenceEqual(other.Enabled, StringComparer.Ordinal);

    public override string ToString() => string.Join(", ", Enabled);

    /// <summary>The file's text. Every ID is quoted, so none can read as another YAML value.</summary>
    public string ToYaml()
    {
        var text = new StringBuilder();
        text.Append("# The packs to load, in order: when two packs override the same ID, the later one wins.\n");
        text.Append("# A pack always loads after the packs it depends on. Packs not listed are installed but not loaded.\n");
        text.Append("# The game's Mods screen writes this file; it can also be edited by hand.\n");
        text.Append("schema: ").Append(Schema).Append('\n');
        if (Enabled.Count == 0)
        {
            text.Append("enabled: []\n");
            return text.ToString();
        }
        text.Append("enabled:\n");
        foreach (string id in Enabled)
            text.Append("  - \"").Append(id).Append("\"\n");
        return text.ToString();
    }

    /// <summary>
    /// Reads a load order file. Null, with the reasons, if it can't be read; IDs that aren't pack IDs make it unreadable,
    /// IDs of packs that aren't installed don't (the load report lists them as missing).
    /// </summary>
    public static LoadOrder? Read(byte[] bytes, string path, out IReadOnlyList<ContentDiagnostic> diagnostics)
    {
        var bag = new DiagnosticBag();
        LoadOrder? order = null;
        if (StrictYamlReader.Read(bytes, path, YamlLimits.Default, bag) is { } root)
        {
            if (root is not YamlMapping map)
                bag.Error(DiagnosticCodes.LoadOrder, path, root.Line, root.Column, null,
                    $"A load order must be a mapping with schema and enabled, not {root.Describe}.");
            else
            {
                int before = bag.ErrorCount;
                var ctx = new ParseContext(bag, path, "") { DefinitionId = "load order" };
                var f = new FieldReader(ctx, map, "");
                string? schema = f.String("schema", required: true);
                if (schema is not null && schema != Schema)
                    ctx.Error(DiagnosticCodes.LoadOrder, f.At("schema"), $"schema is '{schema}'; a load order uses {Schema}.");
                IReadOnlyList<string> enabled = f.Strings("enabled", true, IdRules.IsNamespace, "a pack ID");
                f.Finish();
                if (bag.ErrorCount == before)
                    order = new LoadOrder(enabled);
            }
        }
        diagnostics = bag.Sorted();
        return order;
    }

    public static LoadOrder? Read(string text, string path, out IReadOnlyList<ContentDiagnostic> diagnostics) =>
        Read(Encoding.UTF8.GetBytes(text), path, out diagnostics);
}
