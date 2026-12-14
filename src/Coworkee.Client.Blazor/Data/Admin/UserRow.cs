namespace Coworkee.Client.Blazor.Data.Admin;

/// <summary>A row of the OData set "Users".</summary>
public sealed record UserRow(Guid Id, string Email, string? FirstName, string? LastName, bool IsActive, DateTimeOffset? LastLoginAt, DateTimeOffset CreatedAt,
    DateTimeOffset? LockoutEnd = null, string? PhoneNumber = null, string? Street = null, string? ZipCode = null, string? City = null, string? Country = null,
    string? Properties = null)
{
    public string Name => $"{FirstName} {LastName}".Trim();

    /// <summary>Locked by an administrator or after too many failed sign-ins.</summary>
    public bool IsLocked => LockoutEnd > DateTimeOffset.UtcNow;

    /// <summary>The values of the user fields (<see cref="Contracts.Identity.UserFieldValues"/>).</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public System.Text.Json.Nodes.JsonObject Values => Contracts.Identity.UserFieldValues.Parse(Properties);
}
