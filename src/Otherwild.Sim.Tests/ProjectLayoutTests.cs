using Otherwild.Sim.DemoMode;
using Otherwild.Sim.Testing;
using Xunit;

namespace Otherwild.Sim.Tests;

/// <summary>Step 1.13: demo mode and the test tools are a project of their own, so the sim the game ships is without them.</summary>
public class ProjectLayoutTests
{
    [Fact]
    public void DemoModeAndTheTestTools_LiveInTheToolsProject_NotTheSim()
    {
        Assert.Equal("Otherwild.Sim.Tools", typeof(DemoRun).Assembly.GetName().Name);
        Assert.Equal("Otherwild.Sim.Tools", typeof(SaveFixtures).Assembly.GetName().Name);
        Assert.DoesNotContain(typeof(Simulation).Assembly.GetTypes(),
            t => t.Namespace is "Otherwild.Sim.DemoMode" or "Otherwild.Sim.Testing");
    }
}
