using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.Mailing;
using Coworkee.Core.Results;
using Coworkee.Core.Security;
using Coworkee.Infrastructure.Persistence;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Coworkee.Mailing;

/// <summary>Sends failed mails of the mail log again; mails in any other state are left alone. Returns how many were queued.</summary>
[RequiresPermission(MailPermissions.Log.Manage)]
public sealed record RetryOutgoingMails(RetryOutgoingMailsRequest Request) : ICommand<Result<int>>;

/// <summary>Subject and body of a logged mail as the sender handed it to the provider.</summary>
[RequiresPermission(MailPermissions.Log.Manage)]
public sealed record GetOutgoingMail(Guid Id) : IQuery<Result<RenderedMailDto>>;

internal sealed class RetryOutgoingMailsValidator : AbstractValidator<RetryOutgoingMails>
{
    public const int MaxIds = 1000;

    public RetryOutgoingMailsValidator()
    {
        RuleFor(c => c.Request).NotNull();
        RuleFor(c => c.Request.Ids!.Count).LessThanOrEqualTo(MaxIds).When(c => c.Request?.Ids is not null);
    }
}

internal sealed class GetOutgoingMailValidator : AbstractValidator<GetOutgoingMail>
{
    public GetOutgoingMailValidator() => RuleFor(q => q.Id).NotEmpty();
}

internal sealed class RetryOutgoingMailsHandler(CoworkeeDbContext db, ICurrentUser currentUser)
    : IHandler<RetryOutgoingMails, Result<int>>, IHandler<GetOutgoingMail, Result<RenderedMailDto>>
{
    public async Task<Result<int>> HandleAsync(RetryOutgoingMails command, CancellationToken cancellationToken)
    {
        var tenantId = currentUser.TenantId;
        var failed = db.Set<OutgoingMail>().Where(m => m.TenantId == tenantId && m.Status == OutgoingMailStatus.Failed);
        if (command.Request.Ids is { } ids)
        {
            failed = failed.Where(m => ids.Contains(m.Id));
        }

        if (command.Request.CampaignId is { } campaignId)
        {
            failed = failed.Where(m => m.CampaignId == campaignId);
        }

        // tracked, not ExecuteUpdate: the mail log follows live and MailQueued hands every mail to the sender after the commit
        // ponytail: "every failed mail" loads them all with their bodies; page through them if an organisation collects many thousands
        var mails = await failed.ToListAsync(cancellationToken);
        foreach (var mail in mails)
        {
            mail.Retry();
        }

        return mails.Count;
    }

    public async Task<Result<RenderedMailDto>> HandleAsync(GetOutgoingMail query, CancellationToken cancellationToken)
    {
        var tenantId = currentUser.TenantId;
        var mail = await db.Set<OutgoingMail>().AsNoTracking().Where(m => m.Id == query.Id && m.TenantId == tenantId)
            .Select(m => new RenderedMailDto(m.Subject, m.HtmlBody)).SingleOrDefaultAsync(cancellationToken);
        return mail is null ? Error.NotFound("mail.not_found", "The mail does not exist.") : Result<RenderedMailDto>.Success(mail);
    }
}
