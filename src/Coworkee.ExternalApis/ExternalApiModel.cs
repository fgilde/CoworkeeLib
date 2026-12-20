using System.Text.Json;
using Coworkee.Application.Authorization;
using Coworkee.Contracts.ExternalApis;
using Coworkee.Infrastructure.Auditing;
using Coworkee.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Coworkee.ExternalApis;

internal sealed class ExternalApiModel : IModelContributor
{
    public const int KeyLength = 100;
    public const int TitleLength = 200;
    public const int UrlLength = 2000;

    public void Apply(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ExternalApiConnection>(connection =>
        {
            connection.ToTable("ExternalApiConnections", "cw");
            connection.Property(c => c.Key).HasMaxLength(KeyLength);
            connection.Property(c => c.Title).HasMaxLength(TitleLength);
            connection.Property(c => c.BaseUrl).HasMaxLength(UrlLength);
            connection.Property(c => c.Service).HasMaxLength(TitleLength);
            connection.Property(c => c.Auth).HasConversion<string>().HasMaxLength(30);
            connection.Property(c => c.AuthName).HasMaxLength(TitleLength);
            connection.Property(c => c.KeyLocation).HasConversion<string>().HasMaxLength(10);
            connection.Property(c => c.TokenUrl).HasMaxLength(UrlLength);
            connection.Property(c => c.Scope).HasMaxLength(500);
            connection.Property(c => c.ProtectedSecret).HasMaxLength(4000).IsNotAudited();
            connection.HasIndex(c => new { c.TenantId, c.Key }).IsUnique();
        });
        modelBuilder.Entity<ExternalApiOperation>(operation =>
        {
            operation.ToTable("ExternalApiOperations", "cw");
            operation.Property(o => o.Key).HasMaxLength(KeyLength);
            operation.Property(o => o.Title).HasMaxLength(TitleLength);
            operation.Property(o => o.Method).HasMaxLength(10);
            operation.Property(o => o.Path).HasMaxLength(UrlLength);
            Json(operation.Property(o => o.Parameters));
            operation.Property(o => o.BodyMode).HasConversion<string>().HasMaxLength(20);
            operation.Property(o => o.ItemsPath).HasMaxLength(TitleLength);
            operation.Property(o => o.ResponseMode).HasConversion<string>().HasMaxLength(20);
            operation.Property(o => o.ResultIdPath).HasMaxLength(TitleLength);
            operation.Property(o => o.StatusPath).HasMaxLength(UrlLength);
            operation.Property(o => o.StatusField).HasMaxLength(TitleLength);
            operation.HasIndex(o => new { o.TenantId, o.ConnectionId, o.Key }).IsUnique();
        });
        modelBuilder.Entity<ExternalApiBinding>(binding =>
        {
            binding.ToTable("ExternalApiBindings", "cw");
            binding.Property(b => b.EntitySet).HasMaxLength(TitleLength);
            binding.Property(b => b.Title).HasMaxLength(TitleLength);
            binding.HasIndex(b => new { b.TenantId, b.EntitySet });
        });
        modelBuilder.Entity<ExternalApiJob>(job =>
        {
            job.ToTable("ExternalApiJobs", "cw");
            job.Property(j => j.EntitySet).HasMaxLength(TitleLength);
            job.Property(j => j.Url).HasMaxLength(8000);
            Json(job.Property(j => j.Headers));
            job.Property(j => j.Status).HasConversion<string>().HasMaxLength(20);
            job.Property(j => j.ResultId).HasMaxLength(500);
            job.Property(j => j.Error).HasMaxLength(4000);
            job.Property(j => j.Explanation).HasMaxLength(4000);
            // what was sent and answered stays in the job's log, not in the audit trail
            job.Property(j => j.Body).IsNotAudited();
            job.Property(j => j.Headers).IsNotAudited();
            job.Property(j => j.Url).IsNotAudited();
            job.Property(j => j.Result).IsNotAudited();
            job.HasIndex(j => new { j.TenantId, j.CreatedAt });
            job.HasIndex(j => new { j.TenantId, j.CreatedBy, j.CreatedAt });
        });
        modelBuilder.Entity<ExternalApiCall>(call =>
        {
            call.ToTable("ExternalApiCalls", "cw");
            call.Property(c => c.Kind).HasMaxLength(20);
            call.Property(c => c.Error).HasMaxLength(4000);
            call.HasIndex(c => new { c.JobId, c.CreatedAt });
        });
    }

    private static void Json<T>(PropertyBuilder<T> property)
        where T : class, new() =>
        property.HasConversion(
            value => JsonSerializer.Serialize(value, JsonSerializerOptions.Web),
            json => string.IsNullOrWhiteSpace(json) ? new T() : JsonSerializer.Deserialize<T>(json, JsonSerializerOptions.Web) ?? new T(),
            new ValueComparer<T>(
                (a, b) => JsonSerializer.Serialize(a, JsonSerializerOptions.Web) == JsonSerializer.Serialize(b, JsonSerializerOptions.Web),
                value => JsonSerializer.Serialize(value, JsonSerializerOptions.Web).GetHashCode(StringComparison.Ordinal),
                value => JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(value, JsonSerializerOptions.Web), JsonSerializerOptions.Web)!));
}

internal sealed class ExternalApiPermissionDefinitions : IPermissionDefinitionContributor
{
    public void Define(PermissionDefinitionContext context) =>
        context.Group(ExternalApiPermissions.GroupName, "External APIs")
            .Add(ExternalApiPermissions.Send, "Send records to external APIs and follow own jobs")
            .Add(ExternalApiPermissions.Manage, "Manage connections, operations and bindings of external APIs and see every job", ExternalApiPermissions.Send);
}

internal sealed class ExternalApiSecrets(IDataProtectionProvider provider)
{
    private readonly IDataProtector _protector = provider.CreateProtector("Coworkee.ExternalApis");

    public string Protect(string secret) => _protector.Protect(secret);

    public string Unprotect(string protectedSecret) => _protector.Unprotect(protectedSecret);
}

/// <summary>The jobs of external APIs (section <c>Coworkee:ExternalApis</c>); the addresses, ports and timeout follow <c>Coworkee:Webhooks</c>.</summary>
public sealed class ExternalApiOptions
{
    public const string Section = "Coworkee:ExternalApis";

    /// <summary>Tries of a call that failed on the way (network, timeout, 408, 429, 5xx), the first included.</summary>
    public int MaxAttempts { get; set; } = 3;

    public TimeSpan FirstRetryDelay { get; set; } = TimeSpan.FromSeconds(30);

    public TimeSpan FirstPollDelay { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>The longest wait between two tries or status questions.</summary>
    public TimeSpan MaxDelay { get; set; } = TimeSpan.FromMinutes(10);

    /// <summary>How long the server asks for the status before the job fails.</summary>
    public TimeSpan PollFor { get; set; } = TimeSpan.FromHours(24);

    /// <summary>The characters of a body kept in the log.</summary>
    public int LogBodyLimit { get; set; } = 16_000;

    /// <summary>The most records of one send.</summary>
    public int MostRecords { get; set; } = 500;

    /// <summary>The wait after try or question <paramref name="attempt"/> (1 based): the first delay, doubled each time, capped.</summary>
    public TimeSpan Delay(TimeSpan first, int attempt) => TimeSpan.FromTicks((long)Math.Min(MaxDelay.Ticks, first.Ticks * Math.Pow(2, Math.Min(attempt - 1, 30))));
}
