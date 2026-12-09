using System.ComponentModel;
using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.Data;
using Coworkee.Contracts.Pdf;
using Coworkee.Core.Results;
using Coworkee.OData.Transfer;
using FluentValidation;

namespace Coworkee.Pdf;

// the documents of a set need its view permission, the same as its export: the handlers check it per set (DataRecords)

/// <summary>What the "Download as…" menus of a set offer; empty templates when the set offers no documents.</summary>
[Description("Lists the document templates and formats records of a data set can be downloaded in.")]
public sealed record GetDocumentOptionsQuery(string EntitySet) : IQuery<Result<DocumentOptionsDto>>;

/// <summary>The document of one record: the template (null: the set's first) in the format (null: the first offered).</summary>
public sealed record RenderDocumentQuery(string EntitySet, string Key, string? Template = null, ExportFileFormat? Format = null) : IQuery<Result<ExportFile>>;

/// <summary>The documents of several records as a ZIP, or for PDF merged into one.</summary>
public sealed record RenderDocumentsQuery(string EntitySet, DocumentsRequest Request) : IQuery<Result<ExportFile>>;

/// <summary>The sets document templates can be bound to: those offering documents that the administrator may read.</summary>
[RequiresPermission(PdfPermissions.Templates.Manage)]
public sealed record GetDocumentSetsQuery : IQuery<Result<IReadOnlyList<DocumentSetDto>>>;

/// <summary>Test data for a template of the set: a record with sample values of the fields the administrator may read.</summary>
[RequiresPermission(PdfPermissions.Templates.Manage)]
public sealed record GetDocumentSampleQuery(string EntitySet) : IQuery<Result<DocumentSampleDto>>;

/// <summary>Records of the set for the preview of a template, found by the set's search.</summary>
[RequiresPermission(PdfPermissions.Templates.Manage)]
public sealed record SearchDocumentRecordsQuery(string EntitySet, string? Search) : IQuery<Result<IReadOnlyList<DocumentRecordDto>>>;

internal sealed class RenderDocumentValidator : AbstractValidator<RenderDocumentQuery>
{
    public RenderDocumentValidator()
    {
        RuleFor(q => q.Key).NotEmpty().WithMessage("Name a record.");
        RuleFor(q => q.Format).Must(f => f is null || DataExport.FromTemplate(f.Value)).WithMessage("Choose PDF, Word or HTML.");
    }
}

internal sealed class RenderDocumentsValidator : AbstractValidator<RenderDocumentsQuery>
{
    public RenderDocumentsValidator()
    {
        RuleFor(q => q.Request).NotNull();
        RuleFor(q => q.Request.Keys).NotEmpty().WithMessage("Choose at least one record.").When(q => q.Request is not null);
        RuleFor(q => q.Request.Format).Must(DataExport.FromTemplate).WithMessage("Choose PDF, Word or HTML.").When(q => q.Request is not null);
    }
}
