using System.Net;

namespace Coworkee.AuthServer.Tests;

/// <summary>An app without sign-in templates serves no static files, as before them: no web root warning, no library assets under /_content.</summary>
public sealed class NoTemplateStaticFilesTests(AuthAppWithoutTemplates app) : IClassFixture<AuthAppWithoutTemplates>, IAsyncLifetime
{
    public async ValueTask InitializeAsync() => await app.SetupAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task Without_templates_the_web_root_stays_closed()
    {
        using var asset = await app.Browser().GetAsync("/test-frame.css", TestContext.Current.CancellationToken);
        using var page = await app.Browser().GetAsync("/Account/Login", TestContext.Current.CancellationToken);

        asset.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        page.StatusCode.ShouldBe(HttpStatusCode.OK);
        app.Warnings.Messages.ShouldNotContain(m => m.Contains("WebRootPath", StringComparison.Ordinal));
    }
}
