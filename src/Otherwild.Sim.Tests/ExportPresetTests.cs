using Otherwild.Sim.Tests.ContentLibrary;
using Xunit;

namespace Otherwild.Sim.Tests;

/// <summary>
/// Step 1.16: an exported build carries the content packs (*.yaml) and the testbed map (*.owmap). Godot leaves out
/// files it doesn't import unless an export preset lists them under "Filters to export non-resource files".
/// </summary>
public class ExportPresetTests
{
    [Fact]
    public void EveryExportPreset_KeepsThePacksAndTheMaps()
    {
        string path = Path.Combine(RepoContent.Root, "godot", "export_presets.cfg");
        Assert.True(File.Exists(path), $"{path} is missing.");
        string[] filters = File.ReadAllLines(path)
            .Where(l => l.StartsWith("include_filter=", StringComparison.Ordinal))
            .ToArray();
        Assert.NotEmpty(filters);
        Assert.All(filters, l =>
        {
            string[] globs = l["include_filter=".Length..].Trim('"').Split(',', StringSplitOptions.TrimEntries);
            Assert.Contains("*.yaml", globs);
            Assert.Contains("*.owmap", globs);
        });
    }
}
