namespace Coworkee.Ide;

/// <summary>
/// How an operation runs: <paramref name="TrackChanges"/> lists the files it wrote and opens one in the IDE; <paramref name="OpenAfter"/> (relative to the solution) is that file;
/// <paramref name="Since"/> is a snapshot taken before a series of operations, so the list covers all of them.
/// </summary>
public sealed record OperationOptions(bool TrackChanges = false, string? OpenAfter = null, IReadOnlyDictionary<string, (long Length, DateTime Written)>? Since = null);
