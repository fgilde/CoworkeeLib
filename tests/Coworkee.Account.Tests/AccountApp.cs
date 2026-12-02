using System.Collections.Concurrent;
using System.Net.Http.Json;
using Coworkee.AspNetCore;
using Coworkee.Contracts.Identity;
using Coworkee.Core.Modularity;
using Coworkee.Core.Security;
using Coworkee.Identity.Setup;
using Coworkee.Infrastructure.Persistence;
using Coworkee.Mailing;
using Coworkee.Testing;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

[assembly: AssemblyFixture(typeof(Coworkee.Account.Tests.AccountApp))]
[assembly: CollectionBehavior(CollectionBehavior.CollectionPerAssembly)]

namespace Coworkee.Account.Tests;

public sealed class AccountApp : DatabaseFixture
{
    public WebApplication App { get; private set; } = null!;

    public CapturingMailSender Mails { get; } = new();

    /// <summary>Answers the captcha providers' verify calls.</summary>
    public StubHttpHandler CaptchaHttp { get; } = new();

    protected override string[] SchemasToExclude => ["hangfire"];

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Coworkee:SetupToken"] = "token",
            ["ConnectionStrings:test"] = ConnectionString,
            ["Coworkee:Database:Provider"] = Provider,
            ["Coworkee:Jobs:ConnectionStringName"] = "test",
            ["Coworkee:Jobs:RunServer"] = "false",
            ["Coworkee:Account:PublicAuthUrl"] = "https://auth.test",
        });
        builder.AddCoworkee<TestAccountModule>();
        builder.Services.AddTestAuthentication();
        builder.Services.RemoveAll<IMailSender>();
        builder.Services.AddSingleton<IMailSender>(Mails);
        builder.Services.AddHttpClient(Captcha.CaptchaVerifier.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => CaptchaHttp);
        App = builder.Build();
        await using (var scope = App.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<AccountTestDbContext>().Database.EnsureCreatedAsync();
        }

        App.UseCoworkee();
        await App.StartAsync();
    }

    public override async ValueTask DisposeAsync()
    {
        await App.DisposeAsync();
        await base.DisposeAsync();
    }

    public async Task<SetupResultDto> SetupAsync()
    {
        await ResetAsync();
        Mails.Sent.Clear();
        App.Services.GetRequiredService<SystemStateCache>().Reset();
        var response = await App.GetTestClient().PostAsJsonAsync("/api/v1/setup/complete",
            new CompleteSetupRequest("token", "Acme", "admin@acme.test", "Admin#12345", "Ada", "Admin"));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<SetupResultDto>())!;
    }

    public async Task SetSettingAsync(string name, string value, Guid? tenantId = null)
    {
        using var actor = CurrentUserScope.Begin(new ImpersonatedUser(null, null));
        await using var scope = App.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AccountTestDbContext>();
        db.Add(new Coworkee.Settings.SettingValue { Name = name, Scope = tenantId is null ? Coworkee.Contracts.Settings.SettingScope.Global : Coworkee.Contracts.Settings.SettingScope.Tenant, ScopeKey = tenantId, Value = value });
        await db.SaveChangesAsync();
        await App.Services.GetRequiredService<Microsoft.Extensions.Caching.Hybrid.HybridCache>().RemoveByTagAsync("coworkee:settings");
    }

    /// <summary>An administrator (system role) of another organisation than the system one.</summary>
    public Task<(Guid UserId, Guid TenantId)> CreateTenantAdminAsync() => InScopeAsync(null, null, async sp =>
    {
        var db = sp.GetRequiredService<AccountTestDbContext>();
        var tenant = new Coworkee.Identity.Domain.Tenant { Name = "Other", Identifier = "other-" + Guid.NewGuid().ToString("N")[..8] };
        var email = $"admin-{Guid.NewGuid():N}@other.test";
        var user = new Coworkee.Identity.Domain.User { TenantId = tenant.Id, UserName = email, NormalizedUserName = email.ToUpperInvariant(), Email = email, NormalizedEmail = email.ToUpperInvariant() };
        var adminRole = await db.Set<Coworkee.Identity.Domain.Role>().Where(r => r.IsSystem && r.Name == Coworkee.Identity.Domain.SystemRoles.Admin).Select(r => r.Id).SingleAsync();
        db.Add(tenant);
        db.Add(user);
        db.Add(new Microsoft.AspNetCore.Identity.IdentityUserRole<Guid> { UserId = user.Id, RoleId = adminRole });
        await db.SaveChangesAsync();
        return (user.Id, tenant.Id);
    });

    public HttpClient As(Guid userId, Guid tenantId) => App.GetTestClient().AsUser(userId, tenantId);

    public async Task<T> InScopeAsync<T>(Guid? userId, Guid? tenantId, Func<IServiceProvider, Task<T>> action)
    {
        using var actor = CurrentUserScope.Begin(new ImpersonatedUser(userId, tenantId));
        await using var scope = App.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider);
    }
}

public sealed class StubHttpHandler : HttpMessageHandler
{
    public ConcurrentQueue<(HttpRequestMessage Request, string Body)> Requests { get; } = new();

    public Func<HttpRequestMessage, HttpResponseMessage> Respond { get; set; } = _ => new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = JsonContent.Create(new { success = true }) };

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requests.Enqueue((request, request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken)));
        return Respond(request);
    }
}

public sealed record CapturedMail(string To, string Template, object Model);

public sealed class CapturingMailSender : IMailSender
{
    public ConcurrentQueue<CapturedMail> Sent { get; } = new();

    public Task<Guid> QueueAsync(string to, string template, object model, string? culture, Guid? campaignId, CancellationToken cancellationToken)
    {
        Sent.Enqueue(new CapturedMail(to, template, model));
        return Task.FromResult(Guid.CreateVersion7());
    }

    public static string Link(CapturedMail mail, string property) => (string)mail.Model.GetType().GetProperty(property)!.GetValue(mail.Model)!;
}

public sealed class AccountTestDbContext(DbContextOptions<AccountTestDbContext> options, ICurrentUser currentUser, IEnumerable<IModelContributor> contributors)
    : CoworkeeDbContext(options, currentUser, contributors);

[DependsOn(typeof(CoworkeeAccountModule))]
public sealed class TestAccountModule : CoworkeeModule
{
    public override void ConfigureServices(ModuleServiceContext context) =>
        context.Services.AddCoworkeeDbContext<AccountTestDbContext>((provider, options) =>
            options.UseCoworkeeDatabase(provider.GetRequiredService<IConfiguration>(), "test"));
}
