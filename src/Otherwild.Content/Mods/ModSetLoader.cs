#nullable enable
namespace Otherwild.Content;

/// <summary>
/// Loads a mod set (M0): the packs a <see cref="LoadOrder"/> names, from a <see cref="PackCatalog"/>, with the
/// <see cref="ContentLoader"/>. A pack with errors is rejected as a whole, with every pack that depends on it, and the rest
/// load again without it, until a load has no errors. A required pack that's missing or rejected stops everything.
/// <list type="number">
/// <item>The packs asked for: required ones first if the order doesn't list them, then the order's; IDs not installed are missing.</item>
/// <item>Dependencies, before reading any content: a pack needs each one installed, enabled, of a version in range, and not rejected.</item>
/// <item>Load; give each error to the pack whose file it's in; reject those packs and their dependents; repeat.</item>
/// <item>Report: every pack's status and reasons, the final order and where it differs from the one asked for, and every override.</item>
/// </list>
/// Later packs win when they override the same ID; a pack always loads after its dependencies (<see cref="PackOrder"/>).
/// </summary>
public static class ModSetLoader
{
    public static ModLoadReport Load(PackCatalog catalog, LoadOrder order, ModSetOptions options)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(order);
        ArgumentNullException.ThrowIfNull(options);
        var required = new HashSet<string>(options.Required, StringComparer.Ordinal);
        var notes = new List<string>();

        // 1. What was asked for.
        var requested = new List<string>();
        foreach (string id in options.Required)
            if (!order.IsEnabled(id) && catalog.Find(id) is not null)
            {
                requested.Add(id);
                notes.Add($"{id} is required{Because(options)}, so it loads although the load order doesn't list it.");
            }
        requested.AddRange(order.Enabled.Where(id => !requested.Contains(id)));
        var requestedIndex = requested.Select((id, i) => (id, i)).ToDictionary(t => t.id, t => t.i, StringComparer.Ordinal);
        var missing = requested.Where(id => catalog.Find(id) is null).ToList();
        var candidates = requested.Select(catalog.Find).OfType<AvailablePack>().ToList();
        var rejected = new Dictionary<string, (List<string> Reasons, IReadOnlyList<ContentDiagnostic> Diagnostics)>(StringComparer.Ordinal);
        string? failure = null;
        foreach (string id in options.Required.Where(r => catalog.Find(r) is null))
            failure ??= $"the required pack {id} isn't installed{Because(options)}.";

        // 2. Dependencies, before any content is read.
        RejectBrokenDependencies(catalog, candidates, rejected);

        // 3. Load, reject the packs with errors, and load again.
        ContentLoadResult? final = null;
        var lastDiagnostics = new Dictionary<string, List<ContentDiagnostic>>(StringComparer.Ordinal);
        for (int attempt = 0; failure is null && attempt <= candidates.Count; attempt++)
        {
            if (candidates.FirstOrDefault(p => required.Contains(p.Id) && rejected.ContainsKey(p.Id)) is { } broken)
            {
                failure = $"the required pack {broken.Id} can't load ({string.Join("; ", rejected[broken.Id].Reasons)}).";
                break;
            }
            var live = candidates.Where(p => !rejected.ContainsKey(p.Id)).ToList();
            if (live.Count == 0)
            {
                failure = "no pack in the load order can load.";
                break;
            }
            var contentOptions = options.Content with { PreferredOrder = live.Select(p => p.Id).ToList().AsReadOnly() };
            ContentLoadResult result = ContentLoader.LoadFrom(new PackSetSource(live), contentOptions);
            var byRoot = live.ToDictionary(p => p.Root, p => p.Id, StringComparer.Ordinal);
            var perPack = new Dictionary<string, List<ContentDiagnostic>>(StringComparer.Ordinal);
            var loose = new List<ContentDiagnostic>();
            foreach (ContentDiagnostic d in result.Diagnostics)
            {
                if (PackOf(d.File, byRoot) is { } owner)
                    Add(perPack, owner, d);
                else
                    loose.Add(d);
            }
            // Definitions that must be runtime-ready count as errors against the pack whose definition won.
            if (result.Registry is { } loaded && options.MustBeRuntimeReady is { } mustBeReady)
                foreach (ContentId id in loaded.NotRuntimeReady.OrderBy(i => i.Value, StringComparer.Ordinal))
                    if (loaded.TryGet(id, out ContentDefinition? def) && mustBeReady(def))
                    {
                        ContentDiagnostic? note = result.Diagnostics.FirstOrDefault(x => x.Code == DiagnosticCodes.NotRuntimeReady && x.DefinitionId == id.Value);
                        Add(perPack, def.PackId, new ContentDiagnostic(DiagnosticCodes.NotRuntimeReady, ContentSeverity.Error, def.SourcePath,
                            def.SourceLine, 1, id.Value, note?.Message ?? $"NOT_RUNTIME_READY: {id} can't be used at run time yet."));
                    }
            lastDiagnostics = perPack;
            final = result;

            if (loose.Any(d => d.Severity == ContentSeverity.Error))
            {
                failure = "the content has errors that aren't in any pack's files: " +
                    string.Join(" ", loose.Where(d => d.Severity == ContentSeverity.Error).Select(d => d.Message));
                break;
            }
            var withErrors = perPack.Where(kv => kv.Value.Any(d => d.Severity == ContentSeverity.Error)).Select(kv => kv.Key)
                .OrderBy(p => requestedIndex.GetValueOrDefault(p, int.MaxValue)).ToList();
            if (withErrors.Count == 0)
                break;
            foreach (string id in withErrors)
            {
                int errors = perPack[id].Count(d => d.Severity == ContentSeverity.Error);
                rejected[id] = (new List<string> { $"It has {errors} error{(errors == 1 ? "" : "s")} in its files (listed below)." }, perPack[id].AsReadOnly());
            }
            RejectBrokenDependencies(catalog, candidates, rejected);
            final = null;
        }

        // 4. The report.
        ContentRegistry? registry = failure is null ? final?.Registry : null;
        if (registry is null && failure is null)
            failure = "the packs couldn't be loaded together.";
        return Build(catalog, options, requested, requestedIndex, missing, candidates, rejected, registry, final, lastDiagnostics, failure, order, notes);
    }

    static string Because(ModSetOptions options) => options.RequiredReason.Length > 0 ? $" ({options.RequiredReason})" : "";

    static void Add(Dictionary<string, List<ContentDiagnostic>> perPack, string packId, ContentDiagnostic d)
    {
        if (!perPack.TryGetValue(packId, out List<ContentDiagnostic>? list))
            perPack.Add(packId, list = new List<ContentDiagnostic>());
        list.Add(d);
    }

    static IReadOnlyList<ContentDiagnostic> DiagnosticsOf(Dictionary<string, List<ContentDiagnostic>> perPack, string packId)
    {
        if (perPack.TryGetValue(packId, out List<ContentDiagnostic>? list))
            return list.AsReadOnly();
        return Array.Empty<ContentDiagnostic>();
    }

    static string? PackOf(string? file, Dictionary<string, string> byRoot)
    {
        if (file is null)
            return null;
        int slash = file.IndexOf('/');
        return slash > 0 && byRoot.TryGetValue(file[..slash], out string? id) ? id : null;
    }

    /// <summary>Rejects each candidate with a dependency that's missing, disabled, the wrong version or rejected, until nothing changes.</summary>
    static void RejectBrokenDependencies(PackCatalog catalog, List<AvailablePack> candidates,
        Dictionary<string, (List<string> Reasons, IReadOnlyList<ContentDiagnostic> Diagnostics)> rejected)
    {
        var enabled = new HashSet<string>(candidates.Select(p => p.Id), StringComparer.Ordinal);
        bool changed = true;
        while (changed)
        {
            changed = false;
            foreach (AvailablePack pack in candidates)
            {
                if (rejected.ContainsKey(pack.Id))
                    continue;
                var reasons = new List<string>();
                foreach (PackDependency dep in pack.Manifest.Dependencies)
                {
                    AvailablePack? target = catalog.Find(dep.Id);
                    if (target is null)
                        reasons.Add($"It needs pack {dep.Id}, which isn't installed.");
                    else if (!enabled.Contains(dep.Id))
                        reasons.Add($"It needs pack {dep.Id}, which is installed but not enabled.");
                    else if (rejected.ContainsKey(dep.Id))
                        reasons.Add($"It needs pack {dep.Id}, which was rejected.");
                    else if (dep.Version is { } range && !range.Contains(target.Version))
                        reasons.Add($"It needs {dep.Id} {range}, but {dep.Id} {target.Version} is installed.");
                }
                if (reasons.Count == 0)
                    continue;
                rejected[pack.Id] = (reasons, Array.Empty<ContentDiagnostic>());
                changed = true;
            }
        }
    }

    static ModLoadReport Build(PackCatalog catalog, ModSetOptions options, List<string> requested, Dictionary<string, int> requestedIndex,
        List<string> missing, List<AvailablePack> candidates,
        Dictionary<string, (List<string> Reasons, IReadOnlyList<ContentDiagnostic> Diagnostics)> rejected,
        ContentRegistry? registry, ContentLoadResult? final, Dictionary<string, List<ContentDiagnostic>> lastDiagnostics,
        string? failure, LoadOrder order, List<string> notes)
    {
        var required = new HashSet<string>(options.Required, StringComparer.Ordinal);
        var reports = new List<PackReport>();
        var loadedIds = registry?.Packs.Select(p => p.Id).ToList() ?? new List<string>();
        var overrides = registry?.Overrides ?? (IReadOnlyList<ContentOverride>)Array.Empty<ContentOverride>();

        PackReport Base(AvailablePack pack, PackStatus status) => new()
        {
            Id = pack.Id,
            Name = pack.Name,
            Version = pack.Version.ToString(),
            Description = pack.Description,
            Location = pack.Location,
            Folder = pack.FolderName,
            BuiltIn = pack.BuiltIn,
            Required = required.Contains(pack.Id),
            Status = status,
            Dependencies = pack.DependencyIds.ToList().AsReadOnly(),
            RequestedPosition = requestedIndex.TryGetValue(pack.Id, out int at) ? at + 1 : null,
        };

        // Loaded, in load order.
        for (int i = 0; i < loadedIds.Count; i++)
        {
            AvailablePack pack = catalog.Find(loadedIds[i])!;
            var reasons = new List<string>();
            foreach (string dep in pack.DependencyIds)
                if (requestedIndex.TryGetValue(dep, out int depAt) && requestedIndex.TryGetValue(pack.Id, out int packAt) && depAt > packAt)
                    reasons.Add($"The load order lists it before {dep}, which it depends on, so it loads after {dep}.");
            reports.Add(Base(pack, PackStatus.Loaded) with
            {
                LoadedPosition = i + 1,
                Reasons = reasons.AsReadOnly(),
                Diagnostics = DiagnosticsOf(lastDiagnostics, pack.Id),
                Added = registry!.Definitions.Where(d => d.Id.Namespace == pack.Id).Select(d => d.Id).ToList().AsReadOnly(),
                Overrides = overrides.Where(o => o.Packs.Skip(1).Contains(pack.Id)).ToList().AsReadOnly(),
                OverriddenByLater = overrides.Count(o => o.IsOverriddenAfter(pack.Id)),
            });
        }

        // Rejected or blocked, and missing, in the order asked for.
        foreach (string id in requested)
        {
            if (loadedIds.Contains(id))
                continue;
            if (candidates.FirstOrDefault(p => p.Id == id) is { } pack)
            {
                if (rejected.TryGetValue(id, out var why))
                    reports.Add(Base(pack, PackStatus.Rejected) with { Reasons = why.Reasons.AsReadOnly(), Diagnostics = why.Diagnostics });
                else
                    reports.Add(Base(pack, PackStatus.Blocked) with
                    {
                        Reasons = [$"It would load, but nothing loaded: {failure ?? "the set couldn't load."}"],
                        Diagnostics = DiagnosticsOf(lastDiagnostics, id),
                    });
            }
            else if (missing.Contains(id))
                reports.Add(new PackReport
                {
                    Id = id,
                    Status = PackStatus.Missing,
                    Required = required.Contains(id),
                    RequestedPosition = requestedIndex[id] + 1,
                    Reasons = ["The load order lists it, but no pack with this ID is installed."],
                });
        }

        // Installed but not asked for.
        foreach (AvailablePack pack in catalog.Packs)
            if (!requestedIndex.ContainsKey(pack.Id))
                reports.Add(Base(pack, PackStatus.Disabled) with { Reasons = ["It's installed, but the load order doesn't list it."] });

        // Found but unusable.
        foreach (PackProblem problem in catalog.Problems)
        {
            if (problem.PackId is null && problem.Diagnostics.Count == 0)
            {
                notes.Add($"{problem.Location}/{problem.Folder}: {problem.Message}");
                continue;
            }
            reports.Add(new PackReport
            {
                Id = problem.PackId ?? problem.Folder,
                Location = problem.Location,
                Folder = problem.Folder,
                Status = PackStatus.Unusable,
                Reasons = [problem.Message],
                Diagnostics = problem.Diagnostics,
            });
        }

        return new ModLoadReport
        {
            Registry = registry,
            Failure = failure,
            Requested = order,
            Loaded = new LoadOrder(loadedIds),
            Packs = reports.AsReadOnly(),
            Overrides = overrides,
            Diagnostics = registry is not null && final is not null ? final.Diagnostics : [],
            Notes = notes.AsReadOnly(),
        };
    }
}
