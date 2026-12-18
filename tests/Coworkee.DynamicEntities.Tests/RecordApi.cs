using System.Net.Http.Json;
using System.Text.Json;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Contracts.Identity;
using Coworkee.DynamicEntities.Domain;
using Coworkee.Infrastructure.Auditing;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static Coworkee.DynamicEntities.Tests.SchemaApi;

namespace Coworkee.DynamicEntities.Tests;

/// <summary>The records of a set as a client calls them.</summary>
internal static class RecordApi
{
    public const string RecordsRoot = "/api/v1/dynamic";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Values by property name, as a client writes them.</summary>
    public static Dictionary<string, object?> Values(params (string Name, object? Value)[] values) => values.ToDictionary(v => v.Name, v => v.Value);

    public static Task<HttpResponseMessage> PostRecordAsync(this DynamicHost host, string set, Dictionary<string, object?> values, HttpClient? client = null, Guid? ownerId = null) =>
        (client ?? host.Admin).PostAsJsonAsync($"{RecordsRoot}/{set}", new { values, ownerId }, Json, Ct);

    public static Task<HttpResponseMessage> PutRecordAsync(this DynamicHost host, string set, Guid id, Dictionary<string, object?> values, HttpClient? client = null, uint? token = null) =>
        (client ?? host.Admin).PutAsJsonAsync($"{RecordsRoot}/{set}/{id}{Token(token)}", new { values }, Json, Ct);

    public static async Task<DynamicRecordDto> RecordAsync(this DynamicHost host, string set, params (string Name, object? Value)[] values) =>
        await OkAsync<DynamicRecordDto>(await host.PostRecordAsync(set, Values(values)));

    /// <summary>The answer is refused with this code, and names the property.</summary>
    public static async Task RefusedAsync(HttpResponseMessage response, string code, string property)
    {
        var body = await response.Content.ReadAsStringAsync(Ct);
        await SchemaApi.RefusedAsync(response, System.Net.HttpStatusCode.BadRequest, code);
        JsonDocument.Parse(body).RootElement.GetProperty("errors").TryGetProperty(property, out _).ShouldBeTrue(body);
    }

    /// <summary>The stored record as the tenant has it; null when it is deleted or another tenant's.</summary>
    public static Task<DynamicRecord?> RowAsync(this DynamicHost host, string key, Guid id, Guid? tenantId = null) => host.InScopeAsync(tenantId ?? host.TenantId, async services =>
    {
        var type = host.Runtime.Current.Find(key)!.ClrType;
        return (DynamicRecord?)await services.DbContextFor(type).FindAsync(type, [id], Ct);
    });

    public static async Task<int> CountAsync(this DynamicHost host, string set, HttpClient? client = null) =>
        (await host.JsonAsync($"/odata/{set}", client)).GetProperty("value").GetArrayLength();

    public static Task<List<AuditEntry>> AuditAsync(this DynamicApp app, string entityType) => app.WithDbAsync(db =>
        db.Set<AuditEntry>().AsNoTracking().Include(e => e.Changes).Where(e => e.EntityType == entityType).ToListAsync(Ct));

    /// <summary>A user of the host's tenant whose role holds <paramref name="permissions"/>.</summary>
    public static async Task<Guid> UserAsync(this DynamicHost host, params string[] permissions)
    {
        var role = await (await host.Admin.PostAsJsonAsync("/api/v1/identity/roles", new RoleRequest($"Role {Guid.NewGuid():N}", null), Ct)).Content.ReadFromJsonAsync<Guid>(Ct);
        var user = (await (await host.Admin.PostAsJsonAsync("/api/v1/identity/users",
            new CreateUserRequest($"user-{Guid.NewGuid():N}@acme.test", "Passw0rd!x", null, null, RoleIds: [role]), Ct)).Content.ReadFromJsonAsync<UserDto>(Ct))!;
        (await host.Admin.PutAsJsonAsync($"/api/v1/identity/permissions/grants/Role/{role}", new NameListRequest(permissions), Ct)).EnsureSuccessStatusCode();
        return user.Id;
    }

    /// <summary>A second tenant with its administrator, as creating a tenant leaves them (the tenants feature is no part of this app).</summary>
    public static async Task<HttpClient> OtherTenantAsync(this DynamicHost host, DynamicApp app)
    {
        var tenant = await app.WithDbAsync(async db =>
        {
            var added = db.Add(new Coworkee.Identity.Domain.Tenant { Name = "Beta", Identifier = "beta" }).Entity;
            await db.SaveChangesAsync(Ct);
            return added.Id;
        });
        var admin = await host.InScopeAsync(tenant, async services =>
        {
            var user = new Coworkee.Identity.Domain.User { TenantId = tenant, UserName = "admin@beta.test", Email = "admin@beta.test", EmailConfirmed = true };
            (await services.GetRequiredService<Microsoft.AspNetCore.Identity.UserManager<Coworkee.Identity.Domain.User>>().CreateAsync(user, "Admin#12345")).Succeeded.ShouldBeTrue();
            var db = services.GetRequiredService<CoworkeeDbContext>();
            var role = await db.Set<Coworkee.Identity.Domain.Role>().Where(r => r.IsSystem && r.Name == Coworkee.Identity.Domain.SystemRoles.Admin).Select(r => r.Id).SingleAsync(Ct);
            db.Add(new Microsoft.AspNetCore.Identity.IdentityUserRole<Guid> { UserId = user.Id, RoleId = role });
            await db.SaveChangesAsync(Ct);
            return user.Id;
        });
        return host.As(admin, tenant);
    }
}
