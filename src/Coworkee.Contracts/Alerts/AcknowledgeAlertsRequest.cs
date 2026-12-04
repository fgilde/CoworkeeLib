namespace Coworkee.Contracts.Alerts;

public sealed record AcknowledgeAlertsRequest(IReadOnlyList<Guid> Ids);
