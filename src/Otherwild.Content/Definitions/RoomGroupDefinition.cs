#nullable enable
namespace Otherwild.Content;

/// <summary>
/// <c>kind: room_group</c> (M1a). A named list of room names as the facility programmes give them ("Workshop floor",
/// "Bunk room*"), so loot tables can say "workshops" instead of listing a dozen rooms. A name ending in <c>*</c> matches
/// every room whose name starts with the rest.
/// </summary>
public sealed record RoomGroupDefinition : ContentDefinition
{
    public override string Kind => ContentKinds.RoomGroup;

    /// <summary>The room names, in the order written.</summary>
    public IReadOnlyList<string> Rooms { get; init; } = [];

    internal override void WriteFields(CanonicalWriter w) => w.Field("rooms", Rooms);
}
