using Coworkee.Infrastructure.Auditing;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Coworkee.Realtime.Status;

// a status changes many times a day (away and back): no audit entries
internal sealed class UserStatusModelContributor : IModelContributor
{
    public void Apply(ModelBuilder modelBuilder) =>
        modelBuilder.Entity<UserStatus>(status =>
        {
            status.ToTable("UserStatuses", "cw");
            status.Metadata.IsNotAudited();
            status.Property(s => s.Key).HasMaxLength(UserStatusOptions.KeyLength);
            status.Property(s => s.Text).HasMaxLength(UserStatusOptions.TextLength);
            status.HasIndex(s => s.UserId).IsUnique();
        });
}
