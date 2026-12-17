using Coworkee.Contracts.Identity;
using Coworkee.Identity.Domain;
using Coworkee.Identity.Users.Fields;
using Coworkee.Infrastructure.Auditing;
using Coworkee.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Coworkee.Identity.Persistence;

internal sealed class IdentityModelContributor : IModelContributor
{
    private const string Schema = "cw";

    public void Apply(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Tenant>(tenant =>
        {
            tenant.ToTable("Tenants", Schema);
            tenant.Property(t => t.Name).HasMaxLength(200);
            tenant.Property(t => t.Identifier).HasMaxLength(100);
            tenant.HasIndex(t => t.Identifier).IsUnique();
        });

        modelBuilder.Entity<User>(user =>
        {
            user.ToTable("Users", Schema);
            user.HasKey(u => u.Id);
            user.HasIndex(u => u.NormalizedUserName).IsUnique();
            user.HasIndex(u => u.NormalizedEmail);
            user.HasIndex(u => u.TenantId);
            user.Property(u => u.UserName).HasMaxLength(256);
            user.Property(u => u.NormalizedUserName).HasMaxLength(256);
            user.Property(u => u.Email).HasMaxLength(256);
            user.Property(u => u.NormalizedEmail).HasMaxLength(256);
            user.Property(u => u.FirstName).HasMaxLength(100);
            user.Property(u => u.LastName).HasMaxLength(100);
            user.Property(u => u.Street).HasMaxLength(200);
            user.Property(u => u.ZipCode).HasMaxLength(20);
            user.Property(u => u.City).HasMaxLength(100);
            user.Property(u => u.Country).HasMaxLength(100);
            user.Property(u => u.PasswordHash).IsSensitive();
            user.Property(u => u.PasswordHistory).IsSensitive();
            user.Property(u => u.SecurityStamp).IsNotAudited();
            user.Property(u => u.KeptSession).HasMaxLength(100).IsNotAudited();
            user.Property(u => u.ConcurrencyStamp).IsConcurrencyToken().IsNotAudited();
            user.HasOne<Tenant>().WithMany().HasForeignKey(u => u.TenantId);
            user.HasMany<IdentityUserClaim<Guid>>().WithOne().HasForeignKey(c => c.UserId).IsRequired();
            user.HasMany<IdentityUserLogin<Guid>>().WithOne().HasForeignKey(l => l.UserId).IsRequired();
            user.HasMany<IdentityUserToken<Guid>>().WithOne().HasForeignKey(t => t.UserId).IsRequired();
            user.HasMany(u => u.Roles).WithOne().HasForeignKey(r => r.UserId).IsRequired();
            user.HasMany<IdentityUserPasskey<Guid>>().WithOne().HasForeignKey(p => p.UserId).IsRequired();
            // loaded with the user, so OData's Users set shows the real memberships; row filters stay plain Where calls (navigation scope)
            user.Navigation(u => u.Groups).AutoInclude();
        });

        modelBuilder.Entity<UserField>(field =>
        {
            field.ToTable("UserFields", Schema);
            field.Property(f => f.Key).HasMaxLength(50);
            field.HasIndex(f => f.Key).IsUnique();
            field.Property(f => f.Source).HasConversion<string>().HasMaxLength(10);
            field.Property(f => f.Type).HasConversion<string>().HasMaxLength(20);
            field.Property(f => f.Label).HasMaxLength(200);
            field.Property(f => f.Description).HasMaxLength(500);
            field.Property(f => f.Min).HasPrecision(18, 4);
            field.Property(f => f.Max).HasPrecision(18, 4);
            field.Property(f => f.Choices).HasConversion(
                c => c == null ? null : System.Text.Json.JsonSerializer.Serialize(c, (System.Text.Json.JsonSerializerOptions?)null),
                json => json == null ? null : System.Text.Json.JsonSerializer.Deserialize<List<UserFieldChoice>>(json, (System.Text.Json.JsonSerializerOptions?)null),
                new Microsoft.EntityFrameworkCore.ChangeTracking.ValueComparer<List<UserFieldChoice>?>(
                    (a, b) => a == null ? b == null : b != null && a.SequenceEqual(b),
                    c => c == null ? 0 : c.Count,
                    c => c == null ? null : new List<UserFieldChoice>(c)));
            field.Property(f => f.Registration).HasConversion<string>().HasMaxLength(10);
            field.Property(f => f.Step).HasConversion<string>().HasMaxLength(10);
            field.Property(f => f.Profile).HasConversion<string>().HasMaxLength(10);
            field.Property(f => f.Claim).HasMaxLength(50);
            field.Property(f => f.Link).HasMaxLength(500);
        });

        modelBuilder.Entity<Sessions.UserSession>(session =>
        {
            session.ToTable("UserSessions", Schema);
            session.Property(s => s.Id).ValueGeneratedNever();
            session.Property(s => s.ClientId).HasMaxLength(100);
            session.Property(s => s.UserAgent).HasMaxLength(512);
            session.Property(s => s.Device).HasMaxLength(100);
            session.Property(s => s.Browser).HasMaxLength(100);
            session.Property(s => s.IpAddress).HasMaxLength(64);
            session.Property(s => s.EndReason).HasMaxLength(30);
            session.HasIndex(s => new { s.TenantId, s.UserId });
            session.HasOne<User>().WithMany().HasForeignKey(s => s.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Role>(role =>
        {
            role.ToTable("Roles", Schema);
            role.HasKey(r => r.Id);
            role.HasIndex(r => new { r.TenantId, r.NormalizedName }).IsUnique().AreNullsDistinct(false);
            role.Property(r => r.Name).HasMaxLength(256);
            role.Property(r => r.NormalizedName).HasMaxLength(256);
            role.Property(r => r.Description).HasMaxLength(1000);
            role.Property(r => r.ConcurrencyStamp).IsConcurrencyToken().IsNotAudited();
            role.HasMany<IdentityUserRole<Guid>>().WithOne().HasForeignKey(r => r.RoleId).IsRequired();
            role.HasMany<IdentityRoleClaim<Guid>>().WithOne().HasForeignKey(c => c.RoleId).IsRequired();
        });

        modelBuilder.Entity<IdentityUserRole<Guid>>(b => { b.ToTable("UserRoles", Schema); b.HasKey(r => new { r.UserId, r.RoleId }); });
        modelBuilder.Entity<IdentityUserClaim<Guid>>(b => { b.ToTable("UserClaims", Schema); b.HasKey(c => c.Id); });
        modelBuilder.Entity<IdentityRoleClaim<Guid>>(b => { b.ToTable("RoleClaims", Schema); b.HasKey(c => c.Id); });
        modelBuilder.Entity<IdentityUserLogin<Guid>>(b =>
        {
            b.ToTable("UserLogins", Schema);
            b.HasKey(l => new { l.LoginProvider, l.ProviderKey });
            b.Property(l => l.LoginProvider).HasMaxLength(128);
            b.Property(l => l.ProviderKey).HasMaxLength(128);
        });
        modelBuilder.Entity<IdentityUserToken<Guid>>(b =>
        {
            b.ToTable("UserTokens", Schema);
            b.HasKey(t => new { t.UserId, t.LoginProvider, t.Name });
            b.Property(t => t.LoginProvider).HasMaxLength(128);
            b.Property(t => t.Name).HasMaxLength(128);
            b.Property(t => t.Value).IsSensitive();
        });

        modelBuilder.Entity<IdentityUserPasskey<Guid>>(b =>
        {
            b.ToTable("UserPasskeys", Schema);
            // credential ids reach 1023 bytes, beyond the 900 bytes of a clustered key on SQL Server; other providers ignore it
            b.HasKey(p => p.CredentialId).IsClustered(false);
            b.Property(p => p.CredentialId).HasMaxLength(1024);
            b.OwnsOne(p => p.Data, data =>
            {
                data.ToJson();
                data.Property(d => d.PublicKey).IsNotAudited();
                data.Property(d => d.AttestationObject).IsNotAudited();
                data.Property(d => d.ClientDataJson).IsNotAudited();
            });
        });

        modelBuilder.Entity<UserGroup>(group =>
        {
            group.ToTable("Groups", Schema);
            group.Property(g => g.Name).HasMaxLength(200);
            group.Property(g => g.Description).HasMaxLength(1000);
            group.Property(g => g.Code).HasMaxLength(95);
            group.HasOne<UserGroup>().WithMany().HasForeignKey(g => g.ParentId).OnDelete(DeleteBehavior.Restrict);
            group.HasIndex(g => new { g.TenantId, g.Code }).IsUnique();
            // no filter: SQL Server would add "ParentId IS NOT NULL" and leave root names to the handler; its unique indexes treat NULLs as equal
            group.HasIndex(g => new { g.TenantId, g.ParentId, g.Name }).IsUnique().AreNullsDistinct(false).HasFilter(null);
            // at most one default group per tenant; CoworkeeDbContext writes TRUE as 1 for SQL Server
            group.HasIndex(g => new { g.TenantId, g.IsDefault }).IsUnique().HasFilter("\"IsDefault\" = TRUE");
            group.HasMany(g => g.Members).WithOne().HasForeignKey(m => m.GroupId).OnDelete(DeleteBehavior.Cascade);
            group.HasMany(g => g.Roles).WithOne().HasForeignKey(r => r.GroupId).OnDelete(DeleteBehavior.Cascade);
            group.Navigation(g => g.Roles).AutoInclude();
        });

        modelBuilder.Entity<UserGroupMember>(member =>
        {
            member.ToTable("GroupMembers", Schema);
            member.HasKey(m => new { m.GroupId, m.UserId });
            member.HasOne<User>().WithMany(u => u.Groups).HasForeignKey(m => m.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<GroupSelection>(selection =>
        {
            selection.ToTable("GroupSelections", Schema);
            selection.HasKey(s => new { s.UserId, s.GroupId });
            selection.HasOne<User>().WithMany().HasForeignKey(s => s.UserId).OnDelete(DeleteBehavior.Cascade);
            selection.HasOne<UserGroup>().WithMany().HasForeignKey(s => s.GroupId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<UserGroupRole>(groupRole =>
        {
            groupRole.ToTable("GroupRoles", Schema);
            groupRole.HasKey(r => new { r.GroupId, r.RoleId });
            groupRole.HasOne<Role>().WithMany().HasForeignKey(r => r.RoleId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<PermissionGrant>(grant =>
        {
            grant.ToTable("PermissionGrants", Schema);
            grant.Property(g => g.Name).HasMaxLength(200);
            grant.Property(g => g.ProviderType).HasConversion<string>().HasMaxLength(20);
            grant.HasIndex(g => new { g.TenantId, g.Name, g.ProviderType, g.ProviderKey }).IsUnique().AreNullsDistinct(false);
            grant.HasIndex(g => new { g.ProviderType, g.ProviderKey });
        });

        modelBuilder.Entity<CustomPermission>(permission =>
        {
            permission.ToTable("CustomPermissions", Schema);
            permission.Property(p => p.Name).HasMaxLength(200);
            permission.Property(p => p.DisplayName).HasMaxLength(200);
            permission.Property(p => p.Description).HasMaxLength(1000);
            permission.Property(p => p.Group).HasMaxLength(100);
            permission.HasIndex(p => p.Name).IsUnique();
        });

        modelBuilder.Entity<ResourcePermission>(permission =>
        {
            permission.ToTable("ResourcePermissions", Schema);
            permission.Property(p => p.ResourceType).HasMaxLength(100);
            permission.Property(p => p.PrincipalType).HasConversion<string>().HasMaxLength(20);
            permission.HasIndex(p => new { p.ResourceType, p.ResourceId, p.PrincipalType, p.PrincipalId, p.RoleId }).IsUnique();
            permission.HasIndex(p => new { p.PrincipalType, p.PrincipalId });
            permission.HasOne<Role>().WithMany().HasForeignKey(p => p.RoleId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<SystemState>(state =>
        {
            state.ToTable("SystemState", Schema);
            state.HasKey(s => s.Id);
            state.Property(s => s.Id).ValueGeneratedNever();
        });
    }
}
