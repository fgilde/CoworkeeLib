using Coworkee.Domain;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Coworkee.Realtime.Watch;

/// <summary>
/// Where the watch of a set stopped, kept in the app's database while a listener (webhooks) wants the set: after a restart or deploy of every instance
/// the first look goes on from here instead of from the newest row, so nothing changed in between is lost. Moves only forward.
/// </summary>
[NotAudited]
public sealed class RealtimeWatchMark
{
    /// <summary>The watched entity type, as the topics name it.</summary>
    public required string EntityType { get; set; }

    /// <summary>The newest date a look has seen, as UTC ticks (compared in SQL on every database).</summary>
    public long Watermark { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}

internal sealed class RealtimeWatchMarkModel : IModelContributor
{
    public void Apply(ModelBuilder modelBuilder) =>
        modelBuilder.Entity<RealtimeWatchMark>(mark =>
        {
            mark.ToTable("RealtimeWatchMarks", "cw");
            mark.HasKey(m => m.EntityType);
            mark.Property(m => m.EntityType).HasMaxLength(200);
        });
}
