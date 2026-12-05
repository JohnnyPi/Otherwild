#nullable enable
namespace Otherwild.Content;

/// <summary>
/// A pack found by <see cref="PackCatalog.Scan"/> (M0): its manifest, where it is, and its files. Finding a pack
/// doesn't load it; a <see cref="LoadOrder"/> says which packs load, and <see cref="ModSetLoader"/> loads them.
/// </summary>
public sealed class AvailablePack
{
    internal AvailablePack(PackManifest manifest, PackFolder folder, string folderName, string root, IReadOnlyList<ContentFile> files)
    {
        Manifest = manifest;
        Folder = folder;
        FolderName = folderName;
        Root = root;
        Files = files;
    }

    /// <summary>The manifest as read when the pack was found.</summary>
    public PackManifest Manifest { get; }

    public string Id => Manifest.Id;

    /// <summary>The manifest's name, or the ID when it has none.</summary>
    public string Name => Manifest.Name.Length > 0 ? Manifest.Name : Manifest.Id;

    public SemVersion Version => Manifest.Version;

    public string Description => Manifest.Description;

    public PackFolder Folder { get; }

    /// <summary>Where it was found, as the load report names it: <c>built-in</c>, <c>mods</c>.</summary>
    public string Location => Folder.Label;

    public bool BuiltIn => Folder.BuiltIn;

    /// <summary>The pack's folder name inside its location.</summary>
    public string FolderName { get; }

    /// <summary>
    /// The folder the pack's files appear under when a mod set is loaded, and so in its diagnostics: the folder name, or
    /// <c>name@location</c> when two locations have a folder of the same name.
    /// </summary>
    public string Root { get; }

    /// <summary>The pack's files, with paths relative to the pack folder.</summary>
    internal IReadOnlyList<ContentFile> Files { get; }

    /// <summary>The pack IDs it depends on.</summary>
    public IEnumerable<string> DependencyIds => Manifest.Dependencies.Select(d => d.Id);

    public override string ToString() => $"{Id} {Version} ({Location}/{FolderName})";
}
