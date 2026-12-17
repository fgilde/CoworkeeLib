using System.ComponentModel.DataAnnotations;
using System.Text.Json.Nodes;

namespace Coworkee.Identity.Users;

/// <summary>
/// A row of the user import. <c>Groups</c> names groups by name or by path from the root ("Customer A/Hamburg"), <c>Roles</c> roles by name; several are
/// separated by commas or semicolons. An empty <c>UserName</c> is the e-mail address. Passwords are not imported.
/// </summary>
public sealed record UserImportRow(
    [property: Required] string Email,
    string? UserName = null,
    string? FirstName = null,
    string? LastName = null,
    string? PhoneNumber = null,
    string? Street = null,
    string? ZipCode = null,
    string? City = null,
    string? Country = null,
    bool IsActive = true,
    string? Groups = null,
    string? Roles = null,
    JsonObject? Properties = null);
