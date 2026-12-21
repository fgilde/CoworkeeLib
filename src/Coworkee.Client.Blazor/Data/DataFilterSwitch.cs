namespace Coworkee.Client.Blazor.Data;

/// <summary>
/// "Apply the data filters anyway" for a user they do not apply to (an administrator), for this session: every request then carries the header
/// <c>X-Coworkee-Apply-Data-Filters: 1</c>, and the server applies the filters to him as to anyone (lists, dynamic sets, exports). Local copies
/// do not answer while it is on. It never widens what anyone sees.
/// </summary>
public sealed class DataFilterSwitch
{
    public const string Header = "X-Coworkee-Apply-Data-Filters";

    public bool Apply { get; private set; }

    /// <summary>Raised when <see cref="Apply"/> changes: tables load again.</summary>
    public event Action? Changed;

    public void Set(bool apply)
    {
        if (Apply == apply)
        {
            return;
        }

        Apply = apply;
        Changed?.Invoke();
    }
}

/// <summary>Adds the header of <see cref="DataFilterSwitch"/> while it is on; not to the sync of local copies, which hold what the user sees without it.</summary>
internal sealed class DataFilterSwitchHandler(DataFilterSwitch filters) : DelegatingHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (filters.Apply && !request.Headers.Contains(DataFilterSwitch.Header)
            && request.RequestUri?.OriginalString.Contains("api/v1/client-entities", StringComparison.OrdinalIgnoreCase) != true)
        {
            request.Headers.Add(DataFilterSwitch.Header, "1");
        }

        return base.SendAsync(request, cancellationToken);
    }
}
