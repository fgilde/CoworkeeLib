using System.Text.Json;
using Coworkee.Contracts.Data;
using Coworkee.Core.Results;
using Coworkee.Core.Security;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Coworkee.OData.Transfer.Import;

/// <summary>
/// Saved column mappings per set, shared in the organisation; saving a name again replaces the profile. The computed fields are kept in the same
/// JSON as the columns, under <c>=Field</c> (no header starts with "="; readers before them see a column no file has).
/// </summary>
public sealed class ImportProfiles(CoworkeeDbContext db, ImportService imports, ICurrentUser user)
{
    public async Task<Result<IReadOnlyList<ImportProfileDto>>> ListAsync(string entitySet, CancellationToken cancellationToken)
    {
        var import = await imports.FindAsync(entitySet, cancellationToken);
        if (!import.IsSuccess)
        {
            return import.Error!;
        }

        var profiles = await db.Set<ImportProfile>().AsNoTracking().Where(p => p.EntitySet == import.Value.EntitySet).OrderBy(p => p.Name).ToListAsync(cancellationToken);
        return profiles.Select(Dto).ToList();
    }

    public async Task<Result<ImportProfileDto>> SaveAsync(string entitySet, SaveImportProfileRequest request, CancellationToken cancellationToken)
    {
        var import = await imports.FindAsync(entitySet, cancellationToken);
        if (!import.IsSuccess)
        {
            return import.Error!;
        }

        if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Length > 200)
        {
            return Error.Validation(nameof(request.Name), "Give the profile a name of at most 200 characters.");
        }

        if (request.Expressions?.Count > Mapping.MappingEvaluator.MostRules
            || request.Expressions?.FirstOrDefault(e => string.IsNullOrWhiteSpace(e.Target) || e.Target.Length > 200 || Mapping.MappingEvaluator.Problem(e, null) is not null) is not null)
        {
            return Error.Validation(nameof(request.Expressions), "Each computed field names a field and has a formula that reads.");
        }

        var name = request.Name.Trim();
        var profile = await db.Set<ImportProfile>().SingleOrDefaultAsync(p => p.EntitySet == import.Value.EntitySet && p.Name == name, cancellationToken);
        if (profile is null)
        {
            profile = new ImportProfile { TenantId = user.TenantId ?? Guid.Empty, EntitySet = import.Value.EntitySet, Name = name, Columns = "{}" };
            db.Add(profile);
        }

        profile.Columns = JsonSerializer.Serialize(request.Columns.Where(c => !c.Key.StartsWith(Computed, StringComparison.Ordinal))
            .Concat((request.Expressions ?? []).Select(e => KeyValuePair.Create(Computed + e.Target, e.Formula))).ToDictionary());
        (profile.Mode, profile.KeyField, profile.Culture) = (request.Mode, request.KeyField, request.Culture);
        await db.SaveChangesAsync(cancellationToken);
        return Dto(profile);
    }

    public async Task<Result> DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        if (await db.Set<ImportProfile>().SingleOrDefaultAsync(p => p.Id == id, cancellationToken) is not { } profile)
        {
            return Error.NotFound("import.profile_not_found", "There is no such profile.");
        }

        if (await imports.FindAsync(profile.EntitySet, cancellationToken) is { IsSuccess: false } denied)
        {
            return denied.Error!;
        }

        db.Remove(profile);
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    // a prefix no header has (a control character), so a column "=Total" of a spreadsheet stays a column
    private const string Computed = "\u001F=";

    private static ImportProfileDto Dto(ImportProfile profile)
    {
        var columns = JsonSerializer.Deserialize<Dictionary<string, string>>(profile.Columns) ?? [];
        return new(profile.Id, profile.EntitySet, profile.Name, columns.Where(c => !c.Key.StartsWith(Computed, StringComparison.Ordinal)).ToDictionary(), profile.Mode, profile.KeyField, profile.Culture)
        {
            Expressions = [.. columns.Where(c => c.Key.StartsWith(Computed, StringComparison.Ordinal)).Select(c => new MappingRule(c.Key[Computed.Length..], c.Value))],
        };
    }
}
