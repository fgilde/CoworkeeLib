using Coworkee.Infrastructure.Auditing;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Coworkee.AuthServer;

internal sealed class AuthModelContributor : IModelContributor
{
    public void Apply(ModelBuilder modelBuilder)
    {
        modelBuilder.UseOpenIddict<Guid>();
        foreach (var entityType in modelBuilder.Model.GetEntityTypes().Where(t => t.ClrType.Namespace?.StartsWith("OpenIddict", StringComparison.Ordinal) == true))
        {
            entityType.SetSchema("auth");
            entityType.IsNotAudited();
        }

        modelBuilder.Entity<External.SignInProvider>(provider =>
        {
            provider.ToTable("SignInProviders", "cw");
            provider.Property(p => p.Scheme).HasMaxLength(50);
            provider.HasIndex(p => p.Scheme).IsUnique();
            provider.Property(p => p.Source).HasConversion<string>().HasMaxLength(10);
            provider.Property(p => p.Type).HasConversion<string>().HasMaxLength(20);
            provider.Property(p => p.DisplayName).HasMaxLength(100);
            provider.Property(p => p.ButtonLabel).HasMaxLength(100);
            provider.Property(p => p.ConfiguredLabel).HasMaxLength(100);
            provider.Property(p => p.IconUrl).HasMaxLength(500);
            provider.Property(p => p.Authority).HasMaxLength(500);
            provider.Property(p => p.ClientId).HasMaxLength(200);
            provider.Property(p => p.ClientSecret).IsSensitive();
            provider.Property(p => p.DirectoryId).HasMaxLength(100);
            provider.Property(p => p.Domain).HasMaxLength(200);
            provider.Property(p => p.TeamId).HasMaxLength(20);
            provider.Property(p => p.KeyId).HasMaxLength(20);
            provider.Property(p => p.PrivateKey).IsSensitive();
        });
    }
}
