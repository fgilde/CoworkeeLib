namespace Coworkee.Client.Blazor.Data;

/// <summary>
/// "Apply the data filters anyway" for a user they do not apply to (an administrator), for this session: every request then carries the header
/// <c>X-Coworkee-Apply-Data-Filters: 1</c>, and the server applies the filters to him as to anyone (lists, dynamic sets, exports). Local copies
/// do not answer while it is on. It never widens what anyone sees.
/// </summary>
/// <remarks>
/// A singleton: the handlers of IHttpClientFactory live in a DI scope of their own, so a scoped switch would not be the one the table sets. In the
/// WebAssembly client that is the user's own; on the server (prerendering) nothing sets it.
/// </remarks>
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

/// <summary>
/// Adds the header of <see cref="DataFilterSwitch"/> while it is on, only to the app's own API (below <paramref name="baseAddress"/>: another origin
/// would fail its CORS preflight on the unknown header); not to the sync of local copies, which hold what the user sees without it.
/// </summary>
internal sealed class DataFilterSwitchHandler(DataFilterSwitch filters, Uri baseAddress) : DelegatingHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (filters.Apply && !request.Headers.Contains(DataFilterSwitch.Header)
            && (request.RequestUri is not { IsAbsoluteUri: true } address || baseAddress.IsBaseOf(address))
            && request.RequestUri?.OriginalString.Contains("api/v1/client-entities", StringComparison.OrdinalIgnoreCase) != true)
        {
            request.Headers.Add(DataFilterSwitch.Header, "1");
        }

        return base.SendAsync(request, cancellationToken);
    }
}
