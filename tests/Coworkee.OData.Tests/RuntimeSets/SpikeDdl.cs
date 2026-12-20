using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;

namespace Coworkee.OData.Tests.RuntimeSets;

/// <summary>The DDL between two models of the spike context, from EF's own differ and SQL generator: what a migration between them would run.</summary>
internal static class SpikeDdl
{
    /// <summary>The design-time model of the context: the one the differ reads (the runtime model has no migration annotations).</summary>
    public static IModel DesignModel(DbContext context) => context.GetService<IDesignTimeModel>().Model;

    public static IReadOnlyList<MigrationOperation> Operations(IModel? from, IModel to, DbContext context) =>
        context.GetService<IMigrationsModelDiffer>().GetDifferences(from?.GetRelationalModel(), to.GetRelationalModel());

    public static IReadOnlyList<string> Sql(IModel? from, IModel to, DbContext context) =>
        [.. context.GetService<IMigrationsSqlGenerator>().Generate(Operations(from, to, context), to).Select(c => c.CommandText)];
}
