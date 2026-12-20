namespace Coworkee.Contracts.Data;

/// <summary>
/// How one target property gets its value: a formula of the formula language (Coworkee.Formulas) over the source, e.g. <c>{Number}</c>,
/// <c>round({Volume} * 1.19, 2)</c> or <c>upper({Customer.Name})</c>.
/// </summary>
public sealed record MappingRule(string Target, string Formula);
