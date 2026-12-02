using Coworkee.Contracts.RateLimiting;
using Coworkee.Infrastructure.Auditing;
using Coworkee.Infrastructure.Persistence;
using Coworkee.Settings.RateLimits;
using Microsoft.EntityFrameworkCore;

namespace Coworkee.Settings;

internal sealed class SettingsModelContributor : IModelContributor
{
    public void Apply(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<SettingValue>(setting =>
        {
            setting.ToTable("SettingValues", "cw");
            setting.Property(s => s.Name).HasMaxLength(200);
            setting.Property(s => s.Scope).HasConversion<string>().HasMaxLength(20);
            setting.Property(s => s.Value).IsSensitive();
            setting.HasIndex(s => new { s.Name, s.Scope, s.ScopeKey }).IsUnique().AreNullsDistinct(false);
        });
        modelBuilder.Entity<ClientValue>(value =>
        {
            value.ToTable("ClientValues", "cw");
            value.Property(v => v.Key).HasMaxLength(ClientValue.KeyLength);
            // one own value per user and key, and one global value (no user) per organisation and key: no filter, so SQL Server treats null users as
            // equal (it would add "UserId IS NOT NULL"), and PostgreSQL likewise with NULLS NOT DISTINCT
            value.HasIndex(v => new { v.TenantId, v.Key, v.UserId }).IsUnique().HasFilter(null).AreNullsDistinct(false);
        });
        modelBuilder.Entity<RateLimit>(rule =>
        {
            rule.ToTable("RateLimits", "cw");
            rule.Property(r => r.BuiltIn).HasMaxLength(RateLimitRuleRequest.PolicyLength);
            rule.Property(r => r.Target).HasConversion<string>().HasMaxLength(20);
            rule.Property(r => r.Policy).HasMaxLength(RateLimitRuleRequest.PolicyLength);
            rule.Property(r => r.Route).HasMaxLength(RateLimitRuleRequest.RouteLength);
            rule.Property(r => r.Method).HasMaxLength(RateLimitRuleRequest.MethodLength);
            // seconds: SQL Server's time type ends before a day
            rule.Property(r => r.Window).HasConversion(w => (long)w.TotalSeconds, s => TimeSpan.FromSeconds(s));
            rule.Property(r => r.Algorithm).HasConversion<string>().HasMaxLength(20);
            rule.Property(r => r.Partition).HasConversion<string>().HasMaxLength(20);
            rule.Property(r => r.Note).HasMaxLength(RateLimitRuleRequest.NoteLength);
            rule.HasIndex(r => r.BuiltIn).IsUnique();
        });
    }
}
