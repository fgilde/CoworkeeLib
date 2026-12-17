using Coworkee.Contracts.Settings;
using Coworkee.Core.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Settings.Tests;

public sealed class SettingWriteCheckTests(SettingsApp app)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private Task<(Error? Error, int Added)> WriteAsync(string name, string? value) => app.InDbAsync(async db =>
    {
        var writer = new SettingWriter(db, app.App.Services.GetRequiredService<ISettingDefinitionManager>(), app.App.Services.GetRequiredService<SettingProtector>(),
            [new RefusesBad()]);
        var error = await writer.WriteAsync(SettingScope.Global, null, new Dictionary<string, string?> { [name] = value }, Ct);
        return (error, db.ChangeTracker.Entries<SettingValue>().Count(e => e.State == EntityState.Added));
    });

    [Fact]
    public async Task A_check_refuses_the_value_of_its_setting_and_nothing_is_stored()
    {
        var (error, added) = await WriteAsync("Test.Text", "bad");

        error.ShouldNotBeNull();
        error.Kind.ShouldBe(ErrorKind.Validation);
        error.Details!.Keys.ShouldBe(["Test.Text"]);
        error.Message.ShouldBe("bad is refused.");
        added.ShouldBe(0);
        (await WriteAsync("Test.Text", "good")).ShouldBe((null, 1));
    }

    [Fact]
    public async Task Other_settings_are_not_checked() =>
        (await WriteAsync("Test.Secret", "bad")).Error.ShouldBeNull();

    private sealed class RefusesBad : ISettingWriteCheck
    {
        public string Name => "Test.Text";

        public Task<string?> CheckAsync(string? value, CancellationToken cancellationToken) =>
            Task.FromResult(value == "bad" ? "bad is refused." : null);
    }
}
