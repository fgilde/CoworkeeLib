using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Application.Paging;
using Coworkee.Contracts;
using Coworkee.Contracts.Identity;
using Coworkee.Core.Results;
using FluentValidation;

namespace Coworkee.AuthServer.Clients;

[RequiresPermission(IdentityPermissions.Clients.Manage)]
public sealed record GetClients : IQuery<Result<IReadOnlyList<ClientDto>>>;

/// <summary>
/// A page of the clients by client id (<c>GET /api/v1/identity/clients</c>, the Applications page): self-registered clients pile up, so the page is read
/// from the database, never the whole list. <see cref="PageRequest.Search"/> finds the client id, the name or a redirect address.
/// </summary>
[RequiresPermission(IdentityPermissions.Clients.Manage)]
public sealed record GetClientPage(PageRequest Page) : IQuery<Result<PagedResult<ClientDto>>>;

internal sealed class GetClientPageValidator : AbstractValidator<GetClientPage>
{
    public GetClientPageValidator() => RuleFor(q => q.Page).SetValidator(new PageRequestValidator());
}
