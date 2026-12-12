using Shop.Contracts.Sales;

namespace Shop.Web.Client.Api;

public interface ITagsApi
{
    Task SaveAsync(Guid? id, AddEditTagRequest request, CancellationToken cancellationToken = default);

    Task DeleteAsync(IReadOnlyList<Guid> ids, CancellationToken cancellationToken = default);
}
