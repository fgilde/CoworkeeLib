namespace Coworkee.Contracts.Mailing;

/// <summary>Failed mails to send again: the given ones, or without <paramref name="Ids"/> every failed mail (of <paramref name="CampaignId"/> when set).</summary>
public sealed record RetryOutgoingMailsRequest(IReadOnlyList<Guid>? Ids = null, Guid? CampaignId = null);
