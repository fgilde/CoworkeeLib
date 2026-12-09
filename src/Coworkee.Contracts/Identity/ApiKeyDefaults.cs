namespace Coworkee.Contracts.Identity;

/// <summary>How API keys travel: <c>Authorization: Bearer cwk_…</c> (<c>pk_…</c>) or the <see cref="Header"/> header.</summary>
public static class ApiKeyDefaults
{
    public const string Scheme = "ApiKey";

    public const string Prefix = "cwk_";

    /// <summary>The prefix of <see cref="ApiKeyKind.Publishable"/> keys.</summary>
    public const string PublishablePrefix = "pk_";

    public const string Header = "X-Api-Key";

    public const string IdClaim = "coworkee:api_key";

    public const string ScopeClaim = "coworkee:scope";

    /// <summary>The <see cref="ApiKeyKind"/> of the key the request signed in with.</summary>
    public const string KindClaim = "coworkee:api_key_kind";

    public const int MaxLifetimeDays = 366;
}
