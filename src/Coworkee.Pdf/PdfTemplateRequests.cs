using System.ComponentModel;
using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.Data;
using Coworkee.Contracts.Pdf;
using Coworkee.Core.Results;

namespace Coworkee.Pdf;

/// <summary>Whether PDFs are rendered and which list templates exports may use; for every signed-in user (the export menus ask), names only.</summary>
[Description("Tells whether PDF exports are available and lists the PDF list templates of the tenant.")]
public sealed record GetPdfStatusQuery : IQuery<Result<PdfStatusDto>>;

[RequiresPermission(PdfPermissions.Templates.Manage)]
[Description("Lists the PDF templates: those defined in code (changed by the tenant or not) and those administrators created.")]
public sealed record GetPdfTemplatesQuery : IQuery<Result<IReadOnlyList<PdfTemplateSummaryDto>>>;

[RequiresPermission(PdfPermissions.Templates.Manage)]
[Description("Reads a PDF template with body, header, footer, page settings, test data and placeholders.")]
public sealed record GetPdfTemplateQuery(string Key) : IQuery<Result<PdfTemplateDto>>;

/// <summary>Creates the template, or the tenant's version of a code template with this key.</summary>
[RequiresPermission(PdfPermissions.Templates.Manage)]
[Description("Creates or replaces a PDF template (Scriban HTML body, optional header and footer, page settings, test data as a JSON object). A key of a code template overrides it for the tenant.")]
[Coworkee.Contracts.EntityPage("/admin/pdf/templates/{Key}")]
public sealed record SavePdfTemplateCommand(string Key, SavePdfTemplateRequest Template) : ICommand<Result>;

/// <summary>Deletes a created template, or resets a code template to its default.</summary>
[RequiresPermission(PdfPermissions.Templates.Manage)]
[Description("Deletes a PDF template administrators created, or resets a code template to its default.")]
public sealed record DeletePdfTemplateCommand(string Key) : ICommand<Result>;

/// <summary>
/// The file of a template being edited (PDF by default; HTML and Word need no renderer), with its test data, or with the record <paramref name="RecordKey"/> of
/// <paramref name="RecordSet"/> (default: the template's set) as the administrator may read it.
/// </summary>
[RequiresPermission(PdfPermissions.Templates.Manage)]
public sealed record PreviewPdfTemplateQuery(SavePdfTemplateRequest Template, string? RecordSet = null, string? RecordKey = null, ExportFileFormat Format = ExportFileFormat.Pdf)
    : IQuery<Result<byte[]>>;
