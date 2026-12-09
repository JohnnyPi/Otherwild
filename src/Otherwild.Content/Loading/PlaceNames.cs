#nullable enable
using System.Collections.Frozen;

namespace Otherwild.Content;

/// <summary>
/// The places the game's world has (step 2.4): the kinds of facility, and the room names its facility programmes give.
/// The content library doesn't know them, so the host passes them in <see cref="ContentLoadOptions.Places"/>; a load then
/// checks every room group's rooms and every loot row's <c>sites</c> and <c>room_names</c> against them, so a misspelling
/// is an error at load time rather than a room that never gets its loot.
/// </summary>
public sealed class PlaceNames
{
    readonly FrozenSet<string> sites, rooms;

    public PlaceNames(IEnumerable<string> sites, IEnumerable<string> rooms)
    {
        ArgumentNullException.ThrowIfNull(sites);
        ArgumentNullException.ThrowIfNull(rooms);
        this.sites = sites.ToFrozenSet(StringComparer.Ordinal);
        this.rooms = rooms.ToFrozenSet(StringComparer.Ordinal);
        Sites = this.sites.Order(StringComparer.Ordinal).ToList().AsReadOnly();
    }

    /// <summary>The kinds of facility, sorted.</summary>
    public IReadOnlyList<string> Sites { get; }

    public bool HasSite(string kind) => sites.Contains(kind);

    /// <summary>Whether a room has this name, or, for a name ending <c>*</c>, a name that starts with the rest.</summary>
    public bool HasRoom(string name) =>
        name.EndsWith('*') ? rooms.Any(r => r.StartsWith(name[..^1], StringComparison.Ordinal)) : rooms.Contains(name);
}
