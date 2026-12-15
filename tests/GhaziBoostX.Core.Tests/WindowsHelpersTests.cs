using GhaziBoostX.Core.Windows;
using Xunit;

namespace GhaziBoostX.Core.Tests;

public class WindowsHelpersTests
{
    [Fact]
    public void ParsesPowerPlanList_AndActiveMarker()
    {
        const string output =
            "Existing Power Schemes (* Active)\n-----------------------------------\n" +
            "Power Scheme GUID: 381b4222-f694-41f0-9685-ff5bb260df2e  (Balanced) *\n" +
            "Power Scheme GUID: 8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c  (High performance)\n";

        var plans = PowerCfgParser.ParseList(output);

        Assert.Equal(2, plans.Count);
        Assert.True(plans[0].IsActive);
        Assert.Equal("Balanced", plans[0].Name);
        Assert.Equal(PowerCfgParser.HighPerformanceGuid, plans[1].Guid);
        Assert.False(plans[1].IsActive);
    }

    [Fact]
    public void ParsesActiveScheme()
    {
        var p = PowerCfgParser.ParseActive("Power Scheme GUID: 381b4222-f694-41f0-9685-ff5bb260df2e  (Balanced)");
        Assert.NotNull(p);
        Assert.Equal(PowerCfgParser.BalancedGuid, p!.Guid);
    }

    [Fact]
    public void GarbageOutput_ParsesToNothing()
    {
        Assert.Empty(PowerCfgParser.ParseList("nothing useful"));
        Assert.Null(PowerCfgParser.ParseActive("nothing useful"));
    }

    [Fact]
    public void PathGuard_AllowsChildren_RejectsSiblingsAndTraversal()
    {
        var root = Path.Combine(Path.GetTempPath(), "gbx-root");
        Assert.True(PathGuard.IsUnderRoot(Path.Combine(root, "a", "b.txt"), root));
        Assert.False(PathGuard.IsUnderRoot(root + "-other" + Path.DirectorySeparatorChar + "x.txt", root));
        Assert.False(PathGuard.IsUnderRoot(Path.Combine(root, "..", "evil.txt"), root));
        Assert.False(PathGuard.IsUnderRoot(root, root)); // the root itself is not "under" it
    }
}
