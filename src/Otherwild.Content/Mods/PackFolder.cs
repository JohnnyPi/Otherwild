#nullable enable
namespace Otherwild.Content;

/// <summary>
/// A place packs are found (M0): the game's own packs (<see cref="BuiltIn"/>) or a mods folder. The source holds one
/// pack per folder directly inside it, or is a single pack (a <c>pack.yaml</c> at its root). <see cref="Label"/> names
/// it in the load report: <c>built-in</c>, <c>mods</c>.
/// </summary>
public sealed record PackFolder(string Label, IContentSource Source, bool BuiltIn = false);
