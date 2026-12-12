namespace Coworkee.Ide;

/// <summary>How an operation runs: <paramref name="TrackChanges"/> lists the files it wrote and opens one in the IDE; <paramref name="OpenAfter"/> (relative to the solution) is that file.</summary>
public sealed record OperationOptions(bool TrackChanges = false, string? OpenAfter = null);
