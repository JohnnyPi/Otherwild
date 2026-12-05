#nullable enable
namespace Otherwild.Content;

/// <summary>
/// A content source made of chosen packs from any locations (M0): each pack's files appear under its
/// <see cref="AvailablePack.Root"/>, so the loader sees one packs folder. Paths don't reach the fingerprint, so a pack
/// loads the same here as from its own folder.
/// </summary>
public sealed class PackSetSource : IContentSource
{
    readonly IReadOnlyList<AvailablePack> packs;

    public PackSetSource(IEnumerable<AvailablePack> packs, string description = "(mod set)")
    {
        this.packs = packs.ToList().AsReadOnly();
        Description = description;
    }

    public string Description { get; }

    public IEnumerable<ContentFile> Enumerate()
    {
        foreach (AvailablePack pack in packs)
            foreach (ContentFile file in pack.Files)
                yield return new ContentFile(pack.Root + "/" + file.Path, file.Length, file.ReadAllBytes);
    }
}
