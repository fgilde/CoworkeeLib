using System.Security.Cryptography;
using System.Text;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Core.Security;
using Coworkee.Domain;
using Coworkee.DynamicEntities.Domain;
using Coworkee.DynamicEntities.Runtime;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Coworkee.DynamicEntities.Persistence;

/// <summary>
/// The context of the records: the record types of one <see cref="DynamicModelSnapshot"/>, each on its table <c>dyn.&lt;EntitySet&gt;</c>, on the
/// connection of the app's context and with its interceptors, tenant and soft-delete filters. The library's own tables the save pipeline writes (audit
/// trail, snapshots, outbox) are mapped and stay out of its DDL. <see cref="DynamicContexts"/> creates it; it is never pooled.
/// </summary>
/// <remarks>
/// A column never changes once it exists: its name and length come from its <see cref="DynamicColumn"/>, precision and scale from constants per type,
/// and keys and indexes have names that follow from the table and the columns only. So two models of one table differ by what was added.
/// </remarks>
public sealed class DynamicEntitiesDbContext : CoworkeeDbContext
{
    public const string Schema = "dyn";

    internal DynamicEntitiesDbContext(DbContextOptions<DynamicEntitiesDbContext> options, ICurrentUser currentUser, DynamicModelSnapshot snapshot)
        : base(options, currentUser, []) => Snapshot = snapshot;

    public DynamicModelSnapshot Snapshot { get; }

    /// <summary>The table of an entity set: SQLite has no schemas, there it is <c>dyn_&lt;EntitySet&gt;</c>.</summary>
    public static (string Name, string? Schema) Table(string entitySet, bool sqlite) => sqlite ? ($"{Schema}_{entitySet}", null) : (entitySet, Schema);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // before the base: it gives every entity type of the model the tenant and soft-delete filters and the concurrency token
        foreach (var set in Snapshot.Sets)
        {
            Map(modelBuilder.Entity(set.ClrType), set);
        }

        modelBuilder.MapCoworkeeTables();
        base.OnModelCreating(modelBuilder);
    }

    private void Map(EntityTypeBuilder entity, DynamicSetModel set)
    {
        var name = set.Schema.EntitySet;
        var (table, schema) = Table(name, Database.IsSqlite());
        entity.ToTable(table, schema);
        entity.HasKey(nameof(Entity.Id)).HasName(Name("PK", name));
        entity.Property(nameof(DynamicRecord.Display)).HasMaxLength(DynamicRecord.DisplayLength);
        entity.HasIndex(nameof(DynamicRecord.OwnerId)).HasDatabaseName(Name("IX", name, nameof(DynamicRecord.OwnerId)));

        // a key to another schema follows the column, not the version: it stays when the property goes, so no model ever lacks what a model
        // before had. Only the navigation of the type follows the current version (DynamicTypeBuilder).
        // the one the current version uses first: its navigation is a member of the type
        if (set.Columns.Where(c => c.BelongsTo && Target(c) is not null).OrderByDescending(c => Navigation(set, c) is not null).FirstOrDefault() is { } owned)
        {
            entity.HasOne(Target(owned)!, Navigation(set, owned)).WithMany().HasForeignKey(nameof(DynamicRecord.OwnerId)).OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName(Name("FK", name, nameof(DynamicRecord.OwnerId)));
        }

        var current = set.Definition(set.Schema.CurrentVersion);
        foreach (var column in set.Columns)
        {
            if (column.BelongsTo || !set.Members.TryGetValue(column.Id, out var member))
            {
                continue;
            }

            var columns = DynamicNames.Columns(column);
            string[] members = [.. DynamicNames.Columns(member, column.Type)];
            for (var i = 0; i < members.Length; i++)
            {
                entity.Property(members[i]).HasColumnName(columns[i]);
            }

            switch (column.Type)
            {
                case DynamicPropertyType.Number:
                    entity.Property(member).HasPrecision(DynamicClrTypes.Precision, DynamicClrTypes.Scale);
                    break;
                case DynamicPropertyType.Money:
                    entity.Property(member).HasPrecision(DynamicClrTypes.Precision, DynamicClrTypes.Scale);
                    entity.Property(members[1]).HasMaxLength(DynamicClrTypes.CurrencyLength);
                    break;
                case DynamicPropertyType.Reference when Target(column) is { } target:
                    entity.HasOne(target, Navigation(set, column)).WithMany().HasForeignKey(members).OnDelete(DeleteBehavior.Restrict)
                        .HasConstraintName(Name("FK", name, columns[0]));
                    entity.HasIndex(members).HasDatabaseName(Name("IX", name, columns[0]));
                    break;
                default:
                    // the length the column got when it was added, never the property's (that one only validates)
                    if (column.MaxLength is { } length)
                    {
                        entity.Property(member).HasMaxLength(length);
                    }

                    break;
            }

            // the builder leaves a schema out whose column cannot carry the index it asks for; asked again here, the table must never fail on it
            var property = current.Properties.FirstOrDefault(p => p.ColumnId == column.Id);
            if (property is null || !DynamicClrTypes.CanIndex(column.Type))
            {
                continue;
            }

            if (property.Unique)
            {
                // every column is nullable: rows without a value do not collide (SQL Server would treat two nulls as equal)
                var filter = Database.IsSqlServer()
                    ? "[IsDeleted] = 0" + string.Concat(columns.Select(c => $" AND [{c}] IS NOT NULL"))
                    : "\"IsDeleted\" = FALSE";
                entity.HasIndex([nameof(IMultiTenant.TenantId), .. members]).IsUnique().HasFilter(filter).HasDatabaseName(Name("UX", name, [.. columns]));
            }
            else if (property.Indexed)
            {
                entity.HasIndex(members).HasDatabaseName(Name("IX", name, [.. columns]));
            }
        }
    }

    // the record type of the schema a reference column refers to, when the snapshot has it
    private Type? Target(DynamicColumn column) => column is { Type: DynamicPropertyType.Reference, Target: { } key } ? Snapshot.ByKey(key)?.ClrType : null;

    // the member of the type that is the navigation of the column; an old column has none
    private Type? TargetOf(DynamicSetModel set, string member) => set.ClrType.GetProperty(member)?.PropertyType;

    private string? Navigation(DynamicSetModel set, DynamicColumn column) =>
        set.Members.TryGetValue(column.Id, out var member) && TargetOf(set, member) == Target(column) ? member : null;

    // short and from the table and its columns only: a set of 60 characters and a column of 62 stay within the 63 of PostgreSQL, and a name never
    // changes from one model to the next (a property that is renamed keeps its column)
    internal static string Name(string prefix, string entitySet, params string[] columns) =>
        $"{prefix}_{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('|', [entitySet, .. columns]))))[..16]}";
}
