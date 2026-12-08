using YamlDotNet.Core;
using YamlDotNet.Core.Events;

namespace Otherwild.Sim.DemoMode;

/// <summary>
/// Reads a small YAML file (a demo character) into plain values: a mapping becomes a
/// <see cref="Dictionary{TKey, TValue}"/> of string keys, a list a <see cref="List{T}"/>, a value its text. Like the
/// content library's reader, it uses YamlDotNet's low-level event parser only, so the file can't construct anything;
/// it refuses tags, aliases, keys that aren't plain values, duplicate keys and more than one document.
/// </summary>
public static class SpecYaml
{
    /// <summary>The largest file it reads.</summary>
    public const int MaxChars = 64 * 1024;

    /// <summary>The file's one document; throws <see cref="FormatException"/> with the line on any problem.</summary>
    public static object Read(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length > MaxChars)
            throw new FormatException($"The file is over {MaxChars} characters.");
        text = text.Replace("\r\n", "\n").Replace('\r', '\n');
        var parser = new Parser(new StringReader(text));
        var stack = new Stack<(object Node, string? PendingKey)>();
        object? root = null;
        int documents = 0;
        try
        {
            while (parser.MoveNext())
            {
                if (parser.Current is not { } e)
                    continue;
                int line = (int)e.Start.Line;
                switch (e)
                {
                    case DocumentStart:
                        if (++documents > 1)
                            throw new FormatException($"Line {line}: only one YAML document is allowed.");
                        break;
                    case AnchorAlias:
                        throw new FormatException($"Line {line}: aliases aren't allowed.");
                    case Scalar s:
                        CheckTag(s, line);
                        Add(s.Value, line, isKeyCandidate: s.Style == ScalarStyle.Plain);
                        break;
                    case SequenceStart q:
                        CheckTag(q, line);
                        stack.Push((new List<object>(), null));
                        break;
                    case MappingStart m:
                        CheckTag(m, line);
                        stack.Push((new Dictionary<string, object>(StringComparer.Ordinal), null));
                        break;
                    case SequenceEnd:
                    case MappingEnd:
                    {
                        var (node, pending) = stack.Pop();
                        if (pending is not null)
                            throw new FormatException($"Line {line}: the key '{pending}' has no value.");
                        Add(node, line, isKeyCandidate: false);
                        break;
                    }
                }
            }
        }
        catch (YamlException ex)
        {
            throw new FormatException($"Line {ex.Start.Line}: {ex.Message}", ex);
        }
        return root ?? throw new FormatException("The file is empty.");

        void Add(object node, int line, bool isKeyCandidate)
        {
            if (stack.Count == 0)
            {
                root = node;
                return;
            }
            var (top, pending) = stack.Pop();
            if (top is List<object> list)
            {
                list.Add(node);
                stack.Push((top, null));
                return;
            }
            var map = (Dictionary<string, object>)top;
            if (pending is null)
            {
                if (node is not string key || !isKeyCandidate)
                    throw new FormatException($"Line {line}: a key must be a plain name.");
                if (map.ContainsKey(key))
                    throw new FormatException($"Line {line}: the key '{key}' appears twice.");
                stack.Push((top, key));
                return;
            }
            map[pending] = node;
            stack.Push((top, null));
        }
    }

    private static void CheckTag(NodeEvent e, int line)
    {
        if (!e.Tag.IsEmpty)
            throw new FormatException($"Line {line}: YAML tags aren't allowed (found {e.Tag.Value}).");
    }
}
