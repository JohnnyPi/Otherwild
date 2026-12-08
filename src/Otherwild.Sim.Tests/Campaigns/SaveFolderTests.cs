using Otherwild.Sim.Campaigns;
using Otherwild.Sim.Tests.ContentLibrary;
using Xunit;

namespace Otherwild.Sim.Tests;

/// <summary>Step 1.14: the host says where saves go. The sim's save paths are relative, and it names no Godot folder.</summary>
public class SaveFolderTests
{
    [Fact]
    public void SavePaths_AreRelative_AndTheSimNamesNoGodotFolder()
    {
        string[] paths = [CampaignSlots.ProfilePath, CampaignSlots.PathOf(1), CampaignSlots.QuickPathOf(3)];
        Assert.Equal(new[] { "profile.json.gz", "campaigns/1/campaign.json.gz", "campaigns/3/quick.json.gz" }, paths);

        string sim = Path.Combine(RepoContent.Root, "src", "Otherwild.Sim");
        string sep = Path.DirectorySeparatorChar.ToString();
        string[] naming = Directory.EnumerateFiles(sim, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains(sep + "bin" + sep) && !f.Contains(sep + "obj" + sep))
            .Where(f => File.ReadAllText(f) is var text && (text.Contains("user://") || text.Contains("res://")))
            .Select(f => Path.GetRelativePath(sim, f))
            .ToArray();
        Assert.Empty(naming);
    }
}
