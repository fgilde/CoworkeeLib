namespace Coworkee.Contracts.Settings;

/// <summary>Something that went wrong recently (a failed job, a mail that could not be sent), shown as it is.</summary>
/// <param name="Key">What the section's actions take to act on this problem alone (an outbox message's or a job's id); none: no action of its own.</param>
public sealed record SystemStatusProblem(string Title, string Message, DateTimeOffset? At = null, string? Key = null);
