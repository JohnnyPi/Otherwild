#nullable enable
namespace Otherwild.Content;

/// <summary>
/// Something in a pack location that isn't an available pack (M0): a folder with no <c>pack.yaml</c>, a manifest that
/// can't be read, or a pack whose ID an earlier pack already uses. <see cref="PackId"/> is set when the manifest was read.
/// </summary>
public sealed record PackProblem(string Location, string Folder, string? PackId, string Message, IReadOnlyList<ContentDiagnostic> Diagnostics);

/// <summary>
/// Every pack in a list of <see cref="PackFolder"/>s (M0), found by reading their manifests and nothing else. Packs keep
/// the order of the folders given (the game's own first), and within a folder are sorted by folder name. Pack IDs are
/// unique: a later pack with an ID already taken is a <see cref="PackProblem"/>, not an available pack.
/// </summary>
public sealed class PackCatalog
{
    readonly Dictionary<string, AvailablePack> byId;

    PackCatalog(List<AvailablePack> packs, List<PackProblem> problems)
    {
        Packs = packs.AsReadOnly();
        Problems = problems.AsReadOnly();
        byId = packs.ToDictionary(p => p.Id, StringComparer.Ordinal);
    }

    public IReadOnlyList<AvailablePack> Packs { get; }

    public IReadOnlyList<PackProblem> Problems { get; }

    public AvailablePack? Find(string id) => byId.TryGetValue(id, out AvailablePack? pack) ? pack : null;

    /// <summary>The built-in packs' IDs, in catalog order.</summary>
    public IEnumerable<string> BuiltInIds => Packs.Where(p => p.BuiltIn).Select(p => p.Id);

    public static PackCatalog Scan(IEnumerable<PackFolder> folders, YamlLimits? limits = null)
    {
        limits ??= YamlLimits.Default;
        var packs = new List<AvailablePack>();
        var problems = new List<PackProblem>();
        var roots = new HashSet<string>(StringComparer.Ordinal);
        var ids = new Dictionary<string, AvailablePack>(StringComparer.Ordinal);
        foreach (PackFolder folder in folders)
        {
            List<ContentFile> files = folder.Source.Enumerate().OrderBy(f => f.Path, StringComparer.Ordinal).ToList();
            foreach (var (name, packFiles) in Group(folder, files, problems))
            {
                AvailablePack? pack = Read(folder, name, packFiles, limits, roots, problems);
                if (pack is null)
                    continue;
                if (ids.TryGetValue(pack.Id, out AvailablePack? first))
                {
                    problems.Add(new PackProblem(folder.Label, name, pack.Id,
                        $"Pack ID {pack.Id} is already used by {first.Location}/{first.FolderName}, so this copy is ignored.", []));
                    continue;
                }
                roots.Add(pack.Root);
                ids.Add(pack.Id, pack);
                packs.Add(pack);
            }
        }
        return new PackCatalog(packs, problems);
    }

    /// <summary>Each pack folder's name and files (paths relative to it), in folder-name order.</summary>
    static IEnumerable<(string Name, List<ContentFile> Files)> Group(PackFolder folder, List<ContentFile> files, List<PackProblem> problems)
    {
        if (files.Any(f => f.Path == ManifestReader.FileName))
        {
            // The whole source is one pack.
            string name = FolderNameOf(folder);
            yield return (name, files);
            yield break;
        }
        var byFolder = new SortedDictionary<string, List<ContentFile>>(StringComparer.Ordinal);
        foreach (ContentFile file in files)
        {
            int slash = file.Path.IndexOf('/');
            if (slash <= 0)
                continue; // a loose file in the location itself (a load order, a readme): not part of any pack
            string name = file.Path[..slash];
            if (!byFolder.TryGetValue(name, out List<ContentFile>? list))
                byFolder.Add(name, list = new List<ContentFile>());
            string inside = file.Path[(slash + 1)..];
            list.Add(new ContentFile(inside, file.Length, file.ReadAllBytes));
        }
        foreach (var (name, list) in byFolder)
        {
            if (list.Any(f => f.Path == ManifestReader.FileName))
                yield return (name, list);
            else
                problems.Add(new PackProblem(folder.Label, name, null,
                    $"This folder isn't a pack: there's no {ManifestReader.FileName} directly inside it.", []));
        }
    }

    static string FolderNameOf(PackFolder folder)
    {
        string trimmed = folder.Source.Description.TrimEnd('/', '\\');
        string name = System.IO.Path.GetFileName(trimmed);
        return name.Length > 0 ? name : folder.Label;
    }

    static AvailablePack? Read(PackFolder folder, string name, List<ContentFile> files, YamlLimits limits, HashSet<string> roots,
        List<PackProblem> problems)
    {
        ContentFile manifestFile = files.First(f => f.Path == ManifestReader.FileName);
        var bag = new DiagnosticBag();
        string path = name + "/" + ManifestReader.FileName;
        PackManifest? manifest = null;
        if (manifestFile.Length > limits.MaxFileBytes)
            bag.Error(DiagnosticCodes.FileTooLarge, path, 0, 0, null, $"The file is {manifestFile.Length} bytes; the limit is {limits.MaxFileBytes}.");
        else
        {
            byte[]? bytes = null;
            try
            {
                bytes = manifestFile.ReadAllBytes();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                bag.Error(DiagnosticCodes.FileTooLarge, path, 0, 0, null, $"The file couldn't be read: {ex.Message}");
            }
            if (bytes is not null && StrictYamlReader.Read(bytes, path, limits, bag) is { } node)
                manifest = ManifestReader.Read(node, new ParseContext(bag, path, ""), path, name + "/");
        }
        if (manifest is null)
        {
            problems.Add(new PackProblem(folder.Label, name, null, $"Its {ManifestReader.FileName} can't be read.", bag.Sorted()));
            return null;
        }
        return new AvailablePack(manifest, folder, name, UniqueRoot(name, folder.Label, roots), files.AsReadOnly());
    }

    /// <summary>The folder name, unless another location's pack already appears under it.</summary>
    static string UniqueRoot(string name, string label, HashSet<string> roots)
    {
        string root = Safe(name);
        if (!roots.Contains(root))
            return root;
        string tagged = Safe(name + "@" + label);
        string candidate = tagged;
        for (int n = 2; roots.Contains(candidate); n++)
            candidate = tagged + "-" + n;
        return candidate;
    }

    static string Safe(string segment)
    {
        var chars = segment.Select(c => c is '/' or '\\' or ':' ? '-' : c).ToArray();
        string text = new(chars);
        return text is "" or "." or ".." ? "pack" : text;
    }
}
