namespace Coworkee.Realtime.Watch;

/// <summary>
/// A row a watch found changed: its key, its organisation (null for rows of every organisation), created or updated, and the newest of its dates
/// (the same change found by another instance has the same date).
/// </summary>
public sealed record RealtimeWatchChange(string Id, Guid? TenantId, string Action, DateTimeOffset? ChangedAt = null);
