#nullable enable
namespace Otherwild.Content;

/// <summary>
/// Every diagnostic code the loader emits. Codes are stable: a new check takes a new number, and a retired one
/// is never reused.
/// </summary>
public static class DiagnosticCodes
{
    // Reading a file: 001-009.
    /// <summary>The file is over the size limit, or the source couldn't give it.</summary>
    public const string FileTooLarge = "OW-CONTENT-001";
    /// <summary>The file isn't valid UTF-8.</summary>
    public const string NotUtf8 = "OW-CONTENT-002";
    /// <summary>YAML syntax error, as reported by the parser.</summary>
    public const string YamlSyntax = "OW-CONTENT-003";
    /// <summary>An explicit YAML tag (<c>!foo</c>, <c>!!str</c>); content never uses tags.</summary>
    public const string YamlTag = "OW-CONTENT-004";
    /// <summary>An alias to an anchor that isn't defined yet, or aliases that expand past the node limit.</summary>
    public const string YamlAlias = "OW-CONTENT-005";
    /// <summary>The same key twice in one mapping.</summary>
    public const string DuplicateKey = "OW-CONTENT-006";
    /// <summary>Nested deeper than the depth limit, or more nodes than the node limit.</summary>
    public const string YamlTooDeep = "OW-CONTENT-007";
    /// <summary>An empty file, or more than one YAML document in a file.</summary>
    public const string DocumentCount = "OW-CONTENT-008";
    /// <summary>A mapping key that isn't a plain value (a list or mapping used as a key).</summary>
    public const string ComplexKey = "OW-CONTENT-009";

    // Shape of a definition: 010-013.
    /// <summary><c>schema</c> or <c>kind</c> missing or not one the loader knows.</summary>
    public const string Envelope = "OW-CONTENT-010";
    /// <summary>A field the schema doesn't have.</summary>
    public const string UnknownField = "OW-CONTENT-011";
    /// <summary>A required field is missing or empty.</summary>
    public const string MissingField = "OW-CONTENT-012";
    /// <summary>A field has the wrong type, or a value outside its allowed range or set.</summary>
    public const string BadValue = "OW-CONTENT-013";

    // Identity and references: 014-021.
    /// <summary>A reference to an ID nothing defines.</summary>
    public const string UnresolvedReference = "OW-CONTENT-014";
    /// <summary>Text that isn't a valid content ID.</summary>
    public const string BadId = "OW-CONTENT-015";
    /// <summary>Two definitions with the same ID.</summary>
    public const string DuplicateId = "OW-CONTENT-016";
    /// <summary>A reference to a definition of the wrong kind (a recipe used as an item).</summary>
    public const string WrongKind = "OW-CONTENT-017";
    /// <summary>A reference into a pack that isn't one of the referring pack's dependencies.</summary>
    public const string UndeclaredDependency = "OW-CONTENT-018";
    /// <summary>A definition in another pack's namespace when the pack doesn't depend on that pack (since M0; before, one not listed in <c>replaces</c>).</summary>
    public const string ForeignNamespace = "OW-CONTENT-019";
    /// <summary>A known handler used on the wrong kind of definition, or with data its contract rejects.</summary>
    public const string HandlerMismatch = "OW-CONTENT-020";
    /// <summary>NOT_RUNTIME_READY: an unknown or unimplemented handler, or a draft. A note when authoring, an error at run time.</summary>
    public const string NotRuntimeReady = "OW-CONTENT-021";

    // Narrative: 022-023.
    /// <summary>A broken dialogue graph: a missing start or target node, a repeated node or choice ID.</summary>
    public const string DialogueGraph = "OW-CONTENT-022";
    /// <summary>A dialogue graph that loads but looks wrong: unreachable nodes, ignored choices, dead ends.</summary>
    public const string DialogueShape = "OW-CONTENT-023";
    /// <summary>A narrative entry that isn't finished (no title, no body). An error for ready entries, a warning for drafts.</summary>
    public const string Incomplete = "OW-CONTENT-024";

    // Aliases: 025.
    /// <summary>A <c>catalog:</c> alias that names a definition's ID, or that two definitions both claim (step 2.5).</summary>
    public const string AliasClash = "OW-CONTENT-025";

    // Packs: 030-039.
    /// <summary>No pack manifest found, or a manifest that can't be read.</summary>
    public const string Manifest = "OW-CONTENT-030";
    /// <summary>Two packs with the same ID.</summary>
    public const string DuplicatePack = "OW-CONTENT-031";
    /// <summary>A dependency that isn't in the pack set, or a pack skipped because one of its dependencies failed.</summary>
    public const string MissingDependency = "OW-CONTENT-032";
    /// <summary>Packs that depend on each other in a cycle.</summary>
    public const string DependencyCycle = "OW-CONTENT-033";
    /// <summary>A dependency whose version is outside the range asked for.</summary>
    public const string DependencyVersion = "OW-CONTENT-034";
    /// <summary>An unsafe path (<c>..</c>, absolute), or a YAML file outside every content root.</summary>
    public const string ContentPath = "OW-CONTENT-035";
    /// <summary>The pack's <c>requires_game</c> doesn't include this game version.</summary>
    public const string GameVersion = "OW-CONTENT-036";
    /// <summary>An override that doesn't work: no earlier definition, the wrong kind, or a <c>replaces</c> entry that isn't a dependency's or isn't used.</summary>
    public const string Replace = "OW-CONTENT-037";
    /// <summary>A load order file (<c>load_order.yaml</c>) that can't be read (M0).</summary>
    public const string LoadOrder = "OW-CONTENT-038";
    /// <summary>A pack in a mod set that isn't loaded (M0): rejected for its own errors, a dependency that isn't loaded, or a pack ID already used.</summary>
    public const string PackRejected = "OW-CONTENT-039";

    // The world: 040-049.
    /// <summary>A room group or loot row naming a facility kind or room the world doesn't have (step 2.4; checked when the host gives <see cref="ContentLoadOptions.Places"/>).</summary>
    public const string UnknownPlace = "OW-CONTENT-040";
}
