using System.Diagnostics;

namespace Coworkee.VisualStudio.Core.Tests;

public sealed class ProcessTreeTests
{
    [Fact]
    public async Task A_host_that_stays_is_killed_with_its_children()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "taskkill is Windows only, as Visual Studio");
        var before = Process.GetProcessesByName("PING").Select(p => p.Id).ToHashSet();
        using var parent = Process.Start(new ProcessStartInfo("cmd", "/c ping -n 30 127.0.0.1 >nul") { UseShellExecute = false, CreateNoWindow = true })!;
        Process? child = null;
        for (var i = 0; i < 50 && child is null; i++)
        {
            await Task.Delay(100, TestContext.Current.CancellationToken);
            child = Process.GetProcessesByName("PING").FirstOrDefault(p => !before.Contains(p.Id));
        }

        child.ShouldNotBeNull();
        using (child)
        {
            ProcessTree.EndOrKill(parent, 100);

            parent.HasExited.ShouldBeTrue();
            child.WaitForExit(5000).ShouldBeTrue("the child ends with its parent");
        }
    }

    [Fact]
    public void A_host_that_ends_by_itself_is_left_alone()
    {
        using var quick = Process.Start(new ProcessStartInfo(OperatingSystem.IsWindows() ? "cmd" : "true", OperatingSystem.IsWindows() ? "/c exit 3" : "") { UseShellExecute = false, CreateNoWindow = true })!;

        ProcessTree.EndOrKill(quick, 5000);

        quick.HasExited.ShouldBeTrue();
        if (OperatingSystem.IsWindows())
        {
            quick.ExitCode.ShouldBe(3);
        }
    }
}
