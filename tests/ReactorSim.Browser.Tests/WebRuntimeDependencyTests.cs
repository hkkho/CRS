using ReactorSim.Browser;
using ReactorSim.Core;
using Xunit;

namespace ReactorSim.Browser.Tests;

public sealed class WebRuntimeDependencyTests
{
    [Fact]
    public void WebRuntimeContainsOnlyTheSupportedCpuBridge()
    {
        var core = typeof(EquilibriumCoreProjection).Assembly;
        Assert.DoesNotContain(core.GetTypes(), type =>
            type.Name.StartsWith("GpuSpatialPrototypeFixture", StringComparison.Ordinal));
        Assert.DoesNotContain(core.GetManifestResourceNames(), name => name.EndsWith(".wgsl", StringComparison.Ordinal));
        Assert.Null(typeof(PlaytestBridge).GetMethod("GetGpuPrototypeFixtureJson"));
        Assert.Null(typeof(PlaytestRuntime).GetMethod("GetGpuPrototypeFixtureJson"));
        Assert.DoesNotContain(core.GetReferencedAssemblies(), assembly => assembly.Name == "ReactorSim.Core.Research");
    }
}
