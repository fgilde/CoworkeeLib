using Coworkee.Application.Messaging;
using Coworkee.Contracts.Identity;
using Coworkee.Core.Results;
using Coworkee.Core.Security;
using Coworkee.Identity.Domain;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Coworkee.Identity.Users.Fields;

internal sealed class UserFieldHandlers(CoworkeeDbContext db, UserFieldCatalog catalog, ICurrentUser currentUser, ITenantDirectory tenants, TimeProvider clock)
    : IHandler<GetUserFields, Result<IReadOnlyList<UserFieldDefinition>>>,
      IHandler<GetUserFieldAdmin, Result<IReadOnlyList<UserFieldAdminDto>>>,
      IHandler<CreateUserField, Result<UserFieldAdminDto>>,
      IHandler<UpdateUserField, Result<UserFieldAdminDto>>,
      IHandler<ResetUserField, Result>,
      IHandler<ReorderUserFields, Result>,
      IHandler<ArchiveUserField, Result>,
      IHandler<RestoreUserField, Result>,
      IHandler<DeleteUserFieldValues, Result<int>>
{
    internal static readonly Error Forbidden = Error.Forbidden("auth.forbidden", "User fields are managed from the system tenant.");

    private static readonly Error NotFound = Error.NotFound("user_fields.not_found", "There is no user field with this key.");

    private static readonly Error KeyTaken = Error.Conflict("user_fields.key_taken", "This key is already used by another user field.");

    private static readonly Error NotUi = Error.Conflict("user_fields.not_ui", "Fields of the app's code cannot be deleted; hide them instead.");

    private static readonly Error NoDefaults = Error.Conflict("user_fields.no_defaults", "A field added here has no values of the code to return to.");

    private static readonly Error NotArchived = Error.Conflict("user_fields.not_archived", "Archive the field first.");

    private const int Batch = 500;

    private DbSet<UserField> Rows => db.Set<UserField>();

    public async Task<Result<IReadOnlyList<UserFieldDefinition>>> HandleAsync(GetUserFields query, CancellationToken cancellationToken) =>
        Result<IReadOnlyList<UserFieldDefinition>>.Success((await catalog.GetAsync(cancellationToken)).Active);

    public async Task<Result<IReadOnlyList<UserFieldAdminDto>>> HandleAsync(GetUserFieldAdmin query, CancellationToken cancellationToken)
    {
        if (!await IsHostAsync(cancellationToken))
        {
            return Forbidden;
        }

        var set = catalog.With(await Rows.AsNoTracking().ToListAsync(cancellationToken));
        return Result<IReadOnlyList<UserFieldAdminDto>>.Success([.. set.Entries.OrderBy(e => e.Field.Order).ThenBy(e => e.Field.Key, StringComparer.Ordinal).Select(e => e.ToDto())]);
    }

    public async Task<Result<UserFieldAdminDto>> HandleAsync(CreateUserField command, CancellationToken cancellationToken)
    {
        if (!await IsHostAsync(cancellationToken))
        {
            return Forbidden;
        }

        var rows = await Rows.ToListAsync(cancellationToken);
        var key = command.Field.Key;
        if (Orphan(rows, key) is { } orphan)
        {
            Rows.Remove(orphan);
            rows.Remove(orphan);
        }

        if (rows.Any(r => Same(r.Key, key)) || catalog.With(rows).Entries.Any(e => Same(e.Field.Key, key)))
        {
            return KeyTaken;
        }

        // without an order a new field goes to the end, after every field there is
        var last = catalog.With(rows).Entries.Select(e => e.Field.Order).DefaultIfEmpty(0).Max();
        var row = new UserField { Key = key, Source = UserFieldSource.Ui, Type = command.Field.Type, Order = last + 10 };
        Apply(row, command.Field);
        Rows.Add(row);
        return Dto([.. rows, row], key);
    }

    public async Task<Result<UserFieldAdminDto>> HandleAsync(UpdateUserField command, CancellationToken cancellationToken)
    {
        if (!await IsHostAsync(cancellationToken))
        {
            return Forbidden;
        }

        var rows = await Rows.ToListAsync(cancellationToken);
        if (catalog.With(rows).Entries.FirstOrDefault(e => Same(e.Field.Key, command.Key)) is not { } entry)
        {
            return NotFound;
        }

        var request = command.Field;
        if (entry.Default is null)
        {
            if (!Same(request.Key, entry.Field.Key) || request.Type != entry.Field.Type)
            {
                return Error.Validation(nameof(UserFieldRequest.Key), "The key and the type of a user field cannot change.");
            }

            Apply(rows.Single(r => Same(r.Key, command.Key)), request);
            return Dto(rows, entry.Field.Key);
        }

        var row = rows.FirstOrDefault(r => Same(r.Key, entry.Field.Key));
        if (row is null)
        {
            row = new UserField { Key = entry.Field.Key, Source = entry.Field.Source };
            Rows.Add(row);
            rows.Add(row);
        }

        Override(row, entry.Default, request);
        DropWhenEmpty(row, rows);
        return Dto(rows, entry.Field.Key);
    }

    public async Task<Result> HandleAsync(ResetUserField command, CancellationToken cancellationToken)
    {
        if (!await IsHostAsync(cancellationToken))
        {
            return Forbidden;
        }

        var rows = await Rows.ToListAsync(cancellationToken);
        if (Orphan(rows, command.Key) is { } orphan)
        {
            Rows.Remove(orphan);
            return Result.Success();
        }

        if (catalog.With(rows).Entries.FirstOrDefault(e => Same(e.Field.Key, command.Key)) is not { } entry)
        {
            return NotFound;
        }

        if (entry.Default is null)
        {
            return NoDefaults;
        }

        if (rows.FirstOrDefault(r => Same(r.Key, entry.Field.Key)) is { } row)
        {
            Rows.Remove(row);
        }

        return Result.Success();
    }

    public async Task<Result> HandleAsync(ReorderUserFields command, CancellationToken cancellationToken)
    {
        if (!await IsHostAsync(cancellationToken))
        {
            return Forbidden;
        }

        var rows = await Rows.ToListAsync(cancellationToken);
        var entries = catalog.With(rows).Entries;
        foreach (var (key, index) in command.Keys.Select((k, i) => (k, i)))
        {
            if (entries.FirstOrDefault(e => Same(e.Field.Key, key)) is not { } entry)
            {
                return NotFound;
            }

            var order = index * 10;
            var row = rows.FirstOrDefault(r => Same(r.Key, entry.Field.Key));
            if (entry.Default is null)
            {
                row!.Order = order;
                continue;
            }

            if (row is null && order != entry.Default.Order)
            {
                row = new UserField { Key = entry.Field.Key, Source = entry.Field.Source };
                Rows.Add(row);
                rows.Add(row);
            }

            if (row is not null)
            {
                row.Order = order == entry.Default.Order ? null : order;
                DropWhenEmpty(row, rows);
            }
        }

        return Result.Success();
    }

    public Task<Result> HandleAsync(ArchiveUserField command, CancellationToken cancellationToken) =>
        SetArchivedAsync(command.Key, clock.GetUtcNow(), cancellationToken);

    public Task<Result> HandleAsync(RestoreUserField command, CancellationToken cancellationToken) =>
        SetArchivedAsync(command.Key, null, cancellationToken);

    public async Task<Result<int>> HandleAsync(DeleteUserFieldValues command, CancellationToken cancellationToken)
    {
        if (!await IsHostAsync(cancellationToken))
        {
            return Forbidden;
        }

        var rows = await Rows.ToListAsync(cancellationToken);
        var row = rows.FirstOrDefault(r => r.Key == command.Key);
        if (row is null)
        {
            return NotFound;
        }

        // the values of a field the code no longer has go like those of an archived field
        var orphan = Orphan(rows, row.Key) is not null;
        if (row.Source != UserFieldSource.Ui && !orphan)
        {
            return NotUi;
        }

        if (row.ArchivedAt is null && !orphan)
        {
            return NotArchived;
        }

        // through the change tracker, so every user keeps an audit entry and clients hear of the change; users of every tenant, saved without a
        // tenant of the caller (a foreign tenant's row is refused otherwise) but in his name
        // ponytail: in the request; a background job when installations pass 100k users
        var pattern = $"\"{row.Key}\":";
        var count = 0;
        var kept = new List<Guid>();
        using (CurrentUserScope.Begin(new ImpersonatedUser(currentUser.UserId, null)))
        {
            while (true)
            {
                var users = await db.Set<User>().IgnoreQueryFilters().Where(u => u.Properties != null && u.Properties.Contains(pattern) && !kept.Contains(u.Id))
                    .OrderBy(u => u.Id).Take(Batch).ToListAsync(cancellationToken);
                foreach (var user in users)
                {
                    var values = UserFieldValues.Parse(user.Properties);
                    if (values.Remove(row.Key))
                    {
                        user.Properties = UserFieldValues.Serialize(values);
                        count++;
                    }
                    else
                    {
                        // saved users drop out of the query, these stay: leave them out of the next batch
                        kept.Add(user.Id);
                    }
                }

                await db.SaveChangesAsync(cancellationToken);
                if (users.Count < Batch)
                {
                    break;
                }
            }
        }

        Rows.Remove(row);
        return count;
    }

    private async Task<Result> SetArchivedAsync(string key, DateTimeOffset? archivedAt, CancellationToken cancellationToken)
    {
        if (!await IsHostAsync(cancellationToken))
        {
            return Forbidden;
        }

        var row = await Rows.FirstOrDefaultAsync(r => r.Key == key, cancellationToken);
        if (row is null)
        {
            return (await catalog.GetAsync(cancellationToken)).Entries.Any(e => Same(e.Field.Key, key)) ? NotUi : NotFound;
        }

        if (row.Source != UserFieldSource.Ui)
        {
            return NotUi;
        }

        row.ArchivedAt = archivedAt;
        return Result.Success();
    }

    /// <summary>The override row of a built-in or code field the code no longer has: no field uses it, it only blocks its key.</summary>
    private UserField? Orphan(IReadOnlyList<UserField> rows, string key) =>
        rows.FirstOrDefault(r => Same(r.Key, key)) is { Source: not UserFieldSource.Ui } row && !catalog.With(rows).Entries.Any(e => Same(e.Field.Key, row.Key))
            ? row : null;

    private async Task<bool> IsHostAsync(CancellationToken cancellationToken) =>
        currentUser.TenantId is { } tenantId && await tenants.IsSystemTenantAsync(tenantId, cancellationToken);

    private UserFieldAdminDto Dto(IReadOnlyList<UserField> rows, string key) =>
        catalog.With([.. rows.Where(r => db.Entry(r).State != EntityState.Deleted)]).Entries.Single(e => Same(e.Field.Key, key)).ToDto();

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private static void Apply(UserField row, UserFieldRequest request)
    {
        row.Label = request.Label.Trim();
        row.Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();
        row.Order = request.Order ?? row.Order ?? 0;
        row.Required = request.Required;
        row.MaxLength = request.MaxLength;
        row.Min = request.Min;
        row.Max = request.Max;
        row.Choices = request.Choices is { Count: > 0 } choices ? [.. choices] : null;
        row.Registration = request.Registration;
        row.Step = request.Step;
        row.Profile = request.Profile;
        row.AdminColumn = request.AdminColumn;
        row.Claim = string.IsNullOrWhiteSpace(request.Claim) ? null : request.Claim.Trim();
        row.Link = string.IsNullOrWhiteSpace(request.Link) ? null : request.Link.Trim();
        row.Version = request.Version;
        row.AskExistingUsers = request.AskExistingUsers;
    }

    // a value equal to the code's is stored as null, so the field follows later changes of the code
    private static void Override(UserField row, UserFieldDefinition code, UserFieldRequest request)
    {
        var claim = string.IsNullOrWhiteSpace(request.Claim) ? null : request.Claim.Trim();
        row.Label = Differs(request.Label.Trim(), code.Label);
        row.Description = Differs(string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim(), code.Description);
        row.Order = request.Order is { } order && order != code.Order ? order : null;
        row.Required = request.Required != code.Required ? request.Required : null;
        row.Registration = request.Registration != code.Registration ? request.Registration : null;
        row.Step = request.Step != code.Step ? request.Step : null;
        row.Profile = request.Profile != code.Profile ? request.Profile : null;
        row.AdminColumn = request.AdminColumn != code.AdminColumn ? request.AdminColumn : null;
        row.Claim = claim == code.Claim ? null : claim ?? string.Empty;
        row.AskExistingUsers = request.AskExistingUsers != code.AskExistingUsers ? request.AskExistingUsers : null;
    }

    private static string? Differs(string? value, string? code) => value == code ? null : value ?? string.Empty;

    private void DropWhenEmpty(UserField row, List<UserField> rows)
    {
        if (row is { Label: null, Description: null, Order: null, Required: null, Registration: null, Step: null, Profile: null, AdminColumn: null, Claim: null, AskExistingUsers: null })
        {
            Rows.Remove(row);
            rows.Remove(row);
        }
    }
}
