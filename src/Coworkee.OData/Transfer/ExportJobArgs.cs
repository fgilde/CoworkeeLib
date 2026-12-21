namespace Coworkee.OData.Transfer;

/// <param name="Groups">The groups selected when the export was requested; the job lists the rows of them, as the user's list did.</param>
/// <param name="Mail">Mails the file to the owner and <paramref name="Recipients"/> when it is written.</param>
/// <param name="ApplyDataFilters">The user the data filters do not apply to asked for them (<see cref="DataFilters.DataFilterScope.ApplyHeader"/>): the job applies them too.</param>
public sealed record ExportJobArgs(Guid JobId, Guid[]? Groups = null, bool Mail = false, string[]? Recipients = null, bool ApplyDataFilters = false);
