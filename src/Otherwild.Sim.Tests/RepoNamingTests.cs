using Otherwild.Sim.Tests.ContentLibrary;
using Xunit;

namespace Otherwild.Sim.Tests;

/// <summary>Step 1.18: no file in the repo points at a document from the project's old name.</summary>
public class RepoNamingTests
{
    private static readonly string[] Texts = [".md", ".cs", ".js", ".html", ".yaml", ".ps1", ".json", ".txt", ".tscn", ".cfg"];
    private static readonly string[] Skipped = [".git", ".godot", "bin", "obj", "node_modules", "reports", "build"];

    [Fact]
    public void NoRepoFile_PointsAtAnOldNamedProjectDocument()
    {
        string oldName = "Blue" + "Harvest"; // split so this file doesn't name it
        var naming = new List<string>();
        var folders = new Stack<string>([RepoContent.Root]);
        while (folders.Count > 0)
        {
            string folder = folders.Pop();
            foreach (string sub in Directory.EnumerateDirectories(folder))
                if (!Skipped.Contains(Path.GetFileName(sub)))
                    folders.Push(sub);
            foreach (string file in Directory.EnumerateFiles(folder))
                if (Texts.Contains(Path.GetExtension(file)) && File.ReadAllText(file).Contains(oldName, StringComparison.OrdinalIgnoreCase))
                    naming.Add(Path.GetRelativePath(RepoContent.Root, file));
        }
        Assert.Empty(naming);
    }
}
