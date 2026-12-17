using System.Text.Json.Nodes;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.Identity;
using Coworkee.Core.Results;
using Coworkee.Core.Security;
using Coworkee.Identity.Domain;
using Coworkee.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Coworkee.Identity.Users;

internal sealed class MyProfileHandlers(
    CoworkeeDbContext db, ICurrentUser currentUser, Profile.UserChanges changes, Fields.UserFieldCatalog catalog, Fields.UserFieldValidation fields)
    : IHandler<GetMyProfile, Result<ProfileDto>>, IHandler<UpdateMyProfile, Result<ProfileDto>>
{
    public async Task<Result<ProfileDto>> HandleAsync(GetMyProfile query, CancellationToken cancellationToken) =>
        await MeAsync(cancellationToken) is { } user ? await MapAsync(db, catalog, user, cancellationToken) : UserErrors.NotFound;

    public async Task<Result<ProfileDto>> HandleAsync(UpdateMyProfile command, CancellationToken cancellationToken)
    {
        if (await MeAsync(cancellationToken) is not { } user)
        {
            return UserErrors.NotFound;
        }

        // a built-in the user may not change keeps its value (the validator refused a different one)
        var set = await catalog.GetAsync(cancellationToken);
        string? Value(string key, string? stored, string? requested) =>
            set.Find(key) is { Profile: not UserFieldProfile.Editable } ? stored : Clean(requested);

        var profile = command.Profile;
        user.FirstName = Value(BuiltInUserFields.FirstName, user.FirstName, profile.FirstName);
        user.LastName = Value(BuiltInUserFields.LastName, user.LastName, profile.LastName);
        user.PhoneNumber = Value(BuiltInUserFields.PhoneNumber, user.PhoneNumber, profile.PhoneNumber);
        user.Street = Value(BuiltInUserFields.Street, user.Street, profile.Address?.Street);
        user.ZipCode = Value(BuiltInUserFields.ZipCode, user.ZipCode, profile.Address?.ZipCode);
        user.City = Value(BuiltInUserFields.City, user.City, profile.Address?.City);
        user.Country = Value(BuiltInUserFields.Country, user.Country, profile.Address?.Country);
        user.Properties = await fields.ApplyAsync(user.Properties, profile.Properties, UserFieldEditor.Self, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        await changes.NotifyAsync(user, cancellationToken);
        return await MapAsync(db, catalog, user, cancellationToken);
    }

    private Task<User?> MeAsync(CancellationToken cancellationToken) =>
        db.Set<User>().SingleOrDefaultAsync(u => u.Id == currentUser.UserId && u.TenantId == currentUser.TenantId, cancellationToken);

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    internal static async Task<ProfileDto> MapAsync(CoworkeeDbContext db, Fields.UserFieldCatalog catalog, User user, CancellationToken cancellationToken) =>
        new(user.Email!, user.FirstName, user.LastName, user.PhoneNumber, user.AvatarUrl, Address(user), user.PasswordHash is not null,
            await PasskeyCountAsync(db, user.Id, cancellationToken), Visible(await catalog.GetAsync(cancellationToken), user.Properties));

    // the values of the fields the profile shows; unknown keys and hidden fields stay on the server
    private static JsonObject? Visible(Fields.UserFieldSet set, string? stored)
    {
        var values = new JsonObject();
        foreach (var (key, value) in UserFieldValues.Parse(stored))
        {
            if (!BuiltInUserFields.IsBuiltIn(key) && set.Find(key) is { Profile: not UserFieldProfile.Hidden } field)
            {
                values[field.Key] = value?.DeepClone();
            }
        }

        return values.Count == 0 ? null : values;
    }

    internal static Task<int> PasskeyCountAsync(CoworkeeDbContext db, Guid userId, CancellationToken cancellationToken) =>
        db.Set<IdentityUserPasskey<Guid>>().CountAsync(p => p.UserId == userId, cancellationToken);

    internal static PostalAddress? Address(User user) =>
        (user.Street ?? user.ZipCode ?? user.City ?? user.Country) is null ? null : new PostalAddress(user.Street, user.ZipCode, user.City, user.Country);
}
