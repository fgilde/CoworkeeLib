namespace Coworkee.OData.DataFilters;

/// <summary>Ambient switch for the data filters; lasts until disposed, nested scopes restore the outer value.</summary>
public static class DataFilterScope
{
    private static readonly AsyncLocal<bool> ByKeyValue = new();

    private static readonly AsyncLocal<bool> OffValue = new();

    private static readonly AsyncLocal<Guid?> ExceptValue = new();

    // null: as the request asks; true: Apply; false: Unapplied
    private static readonly AsyncLocal<bool?> AppliedValue = new();

    /// <summary>The request header by which a user the data filters do not apply to (Bypass, every group) asks for them anyway; <c>1</c> asks.</summary>
    public const string ApplyHeader = "X-Coworkee-Apply-Data-Filters";

    /// <summary>The same as a query parameter, for a download the browser opens without headers.</summary>
    public const string ApplyQuery = "applyDataFilters";

    /// <summary>
    /// True while <see cref="Apply"/> is active or the request asks for it (<see cref="ApplyHeader"/>, <see cref="ApplyQuery"/>): what exempts
    /// the user from data filters (Bypass, every group, a group source that sees all) is ignored. It only ever adds filters.
    /// </summary>
    public static bool IsApplied(IServiceProvider services) =>
        AppliedValue.Value ?? (services.GetService(typeof(Microsoft.AspNetCore.Http.IHttpContextAccessor)) as Microsoft.AspNetCore.Http.IHttpContextAccessor)?.HttpContext?.Request is { } request
            && (request.Headers[ApplyHeader] == "1" || request.Query[ApplyQuery] == "1");

    /// <summary>The data filters apply as to any user, e.g. in a job an exempt user started with <see cref="ApplyHeader"/>.</summary>
    public static IDisposable Apply()
    {
        var previous = AppliedValue.Value;
        AppliedValue.Value = true;
        return new RestoreApplied(previous);
    }

    /// <summary>The exemptions count again, whatever the request asks: to tell what <see cref="Apply"/> changes.</summary>
    internal static IDisposable Unapplied()
    {
        var previous = AppliedValue.Value;
        AppliedValue.Value = false;
        return new RestoreApplied(previous);
    }

    public static bool IsByKey => ByKeyValue.Value;

    /// <summary>The stored filter left out while <see cref="Except"/> is active.</summary>
    internal static Guid? Excepted => ExceptValue.Value;

    /// <summary>Every data filter applies but the stored filter <paramref name="filterId"/>, e.g. to count what an edited filter would start from.</summary>
    internal static IDisposable Except(Guid? filterId)
    {
        var previous = ExceptValue.Value;
        ExceptValue.Value = filterId;
        return new RestoreExcept(previous);
    }

    /// <summary>True while <see cref="Off"/> is active: no data filter applies.</summary>
    public static bool IsOff => OffValue.Value;

    /// <summary>No data filter applies (the app's own row filters still do).</summary>
    public static IDisposable Off()
    {
        var previous = OffValue.Value;
        OffValue.Value = true;
        return new RestoreOff(previous);
    }

    /// <summary>
    /// A read of single records (OData by key, opening a record by id): filters that do not apply to details are skipped. Wrap only the read of the set's own
    /// rows: what such a read expands is a list.
    /// </summary>
    public static IDisposable ByKey()
    {
        var previous = ByKeyValue.Value;
        ByKeyValue.Value = true;
        return new Restore(previous);
    }

    private sealed class RestoreExcept(Guid? previous) : IDisposable
    {
        public void Dispose() => ExceptValue.Value = previous;
    }

    private sealed class RestoreApplied(bool? previous) : IDisposable
    {
        public void Dispose() => AppliedValue.Value = previous;
    }

    private sealed class RestoreOff(bool previous) : IDisposable
    {
        public void Dispose() => OffValue.Value = previous;
    }

    private sealed class Restore(bool previous) : IDisposable
    {
        public void Dispose() => ByKeyValue.Value = previous;
    }
}
