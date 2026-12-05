#nullable enable
namespace Otherwild.Content;

/// <summary>
/// One ID that more than one pack defined (M0). <see cref="Packs"/> is every pack that defined it, in load order:
/// the first is the pack that owns the namespace, and the last is the one whose definition is in the registry.
/// A later pack overrides an earlier one by writing the ID with its owner's namespace (<c>otherwild:flashlight</c>),
/// and must depend on the owner.
/// </summary>
public sealed record ContentOverride(ContentId Id, string Kind, IReadOnlyList<string> Packs)
{
    /// <summary>The pack that owns the ID and defined it first.</summary>
    public string Original => Packs[0];

    /// <summary>The pack whose definition the registry holds.</summary>
    public string Winner => Packs[Packs.Count - 1];

    /// <summary>Whether <paramref name="packId"/> defined this ID and a later pack overrode it.</summary>
    public bool IsOverriddenAfter(string packId)
    {
        for (int i = 0; i < Packs.Count - 1; i++)
            if (Packs[i] == packId)
                return true;
        return false;
    }

    /// <summary>The pack that defined it just before <paramref name="packId"/>, or null if that pack didn't override it.</summary>
    public string? Before(string packId)
    {
        for (int i = 1; i < Packs.Count; i++)
            if (Packs[i] == packId)
                return Packs[i - 1];
        return null;
    }

    /// <summary>The chain as text: <c>otherwild → mod-a → mod-b</c>.</summary>
    public string Chain => string.Join(" → ", Packs);
}
