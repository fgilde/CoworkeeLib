using System.Diagnostics;
using Coworkee.Cli.Tests;

namespace Coworkee.Ide.E2E.Tests;

/// <summary>The host never outlives the IDE: it ends when its stdin closes or when the IDE process is gone.</summary>
public sealed class HostProcessTests(TemplateFixture template)
{
    [Fact]
    public async Task The_host_ends_when_stdin_closes()
    {
        var app = await template.CreateAsync("ide-stdin", "--samples", "false");
        await using var ide = await IdeProcess.StartAsync(app);

        await ide.CloseStdinAsync();

        await ide.Process.WaitForExitAsync(TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        ide.Process.ExitCode.ShouldBe(0);
    }

    [Fact]
    public async Task The_host_ends_when_its_parent_ends()
    {
        var app = await template.CreateAsync("ide-parent", "--samples", "false");
        using var parent = Process.Start(OperatingSystem.IsWindows()
            ? new ProcessStartInfo("powershell", "-NoProfile -Command Start-Sleep -Seconds 20") { CreateNoWindow = true }
            : new ProcessStartInfo("sleep", "20"))!;
        await using var ide = await IdeProcess.StartAsync(app, parent: parent.Id);
        ide.Process.HasExited.ShouldBeFalse();

        parent.Kill();
        await parent.WaitForExitAsync(TestContext.Current.CancellationToken);

        await ide.Process.WaitForExitAsync(TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
    }
}
