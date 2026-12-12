using System.ComponentModel;
using Coworkee.Application.Messaging;
using Coworkee.Core.Results;

namespace Coworkee.OData.Transfer;

[AiTool("Lists the filters (facets) of a data set with their values and counts, optionally for an OData filter; set_table_state takes these labels.")]
public sealed record ListFacetsQuery(
    [property: Description("The data set, e.g. Products.")] string EntitySet,
    [property: Description("OData $filter expression.")] string? Filter = null) : IQuery<Result<IReadOnlyList<FacetSummary>>>;

/// <summary>A facet of a data set as the assistant reads it: key, label and up to 30 options with their counts, most rows first.</summary>
public sealed record FacetSummary(string Key, string Label, IReadOnlyList<FacetOptionSummary> Options);

public sealed record FacetOptionSummary(string Label, int Count);
