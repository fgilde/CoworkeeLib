using System.Linq.Expressions;
using System.Reflection;
using Coworkee.Application.Groups;
using Microsoft.EntityFrameworkCore;

namespace Coworkee.OData.Transfer.Import;

public sealed record Lookup(string EntitySet, Type EntityType, PropertyInfo Display)
{
    private static readonly string[] DisplayNames = ["Name", "Title", "DisplayName", "Code", "Key"];

    public static PropertyInfo? DisplayOf(Type entity) =>
        DisplayNames.Select(n => entity.GetProperty(n)).FirstOrDefault(p => p?.PropertyType == typeof(string))
        ?? entity.GetProperties().FirstOrDefault(p => p.PropertyType == typeof(string));

    private static readonly MethodInfo TextsMethod = typeof(Lookup).GetMethod(nameof(TextsOfAsync), BindingFlags.NonPublic | BindingFlags.Static)!;

    /// <summary>The display texts of the rows the current user may read, ordered; null when there are more than <paramref name="max"/> or he may read none.</summary>
    public async Task<IReadOnlyList<string>?> TextsAsync(IServiceProvider services, int max, CancellationToken cancellationToken) =>
        await ODataEntityAccess.IsGrantedAsync(services, EntityType, cancellationToken)
            ? await (Task<IReadOnlyList<string>?>)TextsMethod.MakeGenericMethod(EntityType).Invoke(null, [services, Display, max, cancellationToken])!
            : null;

    private static async Task<IReadOnlyList<string>?> TextsOfAsync<TEntity>(IServiceProvider services, PropertyInfo display, int max, CancellationToken cancellationToken)
        where TEntity : class
    {
        var entity = Expression.Parameter(typeof(TEntity));
        var text = Expression.Lambda<Func<TEntity, string?>>(Expression.Property(entity, display), entity);
        using var unnarrowed = GroupScope.Unnarrowed();
        var visible = await ODataEntityAccess.VisibleAsync<TEntity>(services, cancellationToken);
        var texts = await visible.Select(text).Where(t => t != null && t != string.Empty).Distinct().OrderBy(t => t).Take(max + 1).ToListAsync(cancellationToken);
        return texts.Count > max ? null : [.. texts.OfType<string>()];
    }
}
