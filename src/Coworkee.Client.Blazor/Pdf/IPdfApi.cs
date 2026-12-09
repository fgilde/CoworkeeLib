using Coworkee.Contracts.Data;
using Coworkee.Contracts.Pdf;

namespace Coworkee.Client.Blazor.Pdf;

/// <summary>Document templates, whether PDFs are rendered (<c>/api/v1/pdf</c>) and documents of records (<c>/api/v1/documents</c>, Coworkee.Pdf).</summary>
public interface IPdfApi
{
    /// <summary>Whether PDF exports work and which list templates they may use; for every signed-in user.</summary>
    Task<PdfStatusDto> GetStatusAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<PdfTemplateSummaryDto>> GetTemplatesAsync(CancellationToken cancellationToken = default);

    Task<PdfTemplateDto> GetTemplateAsync(string key, CancellationToken cancellationToken = default);

    /// <summary>Creates the template, or the tenant's version of the code template with this key.</summary>
    Task SaveTemplateAsync(string key, SavePdfTemplateRequest template, CancellationToken cancellationToken = default);

    /// <summary>Deletes a created template, or resets a code template to its default.</summary>
    Task DeleteTemplateAsync(string key, CancellationToken cancellationToken = default);

    /// <summary>The template in <paramref name="format"/> (PDF needs Gotenberg) with its test data, or with the record <paramref name="recordKey"/> of <paramref name="recordSet"/>.</summary>
    Task<byte[]> PreviewAsync(SavePdfTemplateRequest template, string? recordSet = null, string? recordKey = null, ExportFileFormat format = ExportFileFormat.Pdf,
        CancellationToken cancellationToken = default);

    /// <summary>The sets document templates can be bound to, each with its title (English; translate it where shown).</summary>
    Task<IReadOnlyList<DocumentSetDto>> GetDocumentSetsAsync(CancellationToken cancellationToken = default);

    /// <summary>Test data and placeholders for a template of <paramref name="entitySet"/>.</summary>
    Task<DocumentSampleDto> GetDocumentSampleAsync(string entitySet, CancellationToken cancellationToken = default);

    /// <summary>Records of <paramref name="entitySet"/> for the preview, found by the set's search.</summary>
    Task<IReadOnlyList<DocumentRecordDto>> SearchRecordsAsync(string entitySet, string? search, CancellationToken cancellationToken = default);

    /// <summary>The document templates and formats records of <paramref name="entitySet"/> download in; for everyone who may view the set.</summary>
    Task<DocumentOptionsDto> GetDocumentOptionsAsync(string entitySet, CancellationToken cancellationToken = default);

    /// <summary>The document of one record.</summary>
    Task<DocumentFile> DownloadDocumentAsync(string entitySet, string key, string? template, ExportFileFormat format, CancellationToken cancellationToken = default);

    /// <summary>The documents of several records: a ZIP, or one PDF with <see cref="DocumentsRequest.Merge"/>.</summary>
    Task<DocumentFile> DownloadDocumentsAsync(string entitySet, DocumentsRequest request, CancellationToken cancellationToken = default);
}

/// <summary>A downloaded document: its file name, content type and bytes.</summary>
public sealed record DocumentFile(string Name, string ContentType, byte[] Content);

internal sealed class PdfApi(HttpClient http) : Api.ApiClientBase(http), IPdfApi
{
    private const string Root = "api/v1/pdf";

    public Task<PdfStatusDto> GetStatusAsync(CancellationToken cancellationToken = default) => GetAsync<PdfStatusDto>($"{Root}/status", cancellationToken);

    public async Task<IReadOnlyList<PdfTemplateSummaryDto>> GetTemplatesAsync(CancellationToken cancellationToken = default) =>
        await GetAsync<PdfTemplateSummaryDto[]>($"{Root}/templates", cancellationToken);

    public Task<PdfTemplateDto> GetTemplateAsync(string key, CancellationToken cancellationToken = default) =>
        GetAsync<PdfTemplateDto>($"{Root}/templates/{Uri.EscapeDataString(key)}", cancellationToken);

    public Task SaveTemplateAsync(string key, SavePdfTemplateRequest template, CancellationToken cancellationToken = default) =>
        SendAsync(HttpMethod.Put, $"{Root}/templates/{Uri.EscapeDataString(key)}", template, cancellationToken);

    public Task DeleteTemplateAsync(string key, CancellationToken cancellationToken = default) =>
        SendAsync(HttpMethod.Delete, $"{Root}/templates/{Uri.EscapeDataString(key)}", null, cancellationToken);

    public Task<byte[]> PreviewAsync(SavePdfTemplateRequest template, string? recordSet = null, string? recordKey = null, ExportFileFormat format = ExportFileFormat.Pdf,
        CancellationToken cancellationToken = default) =>
        SendAsync<byte[]>(HttpMethod.Post, $"{Root}/templates/preview?format={Name(format)}{Query("set", recordSet)}{Query("record", recordKey)}", template, cancellationToken);

    public async Task<IReadOnlyList<DocumentSetDto>> GetDocumentSetsAsync(CancellationToken cancellationToken = default) =>
        await GetAsync<DocumentSetDto[]>($"{Root}/sets", cancellationToken);

    public Task<DocumentSampleDto> GetDocumentSampleAsync(string entitySet, CancellationToken cancellationToken = default) =>
        GetAsync<DocumentSampleDto>($"{Root}/sets/{Uri.EscapeDataString(entitySet)}/sample", cancellationToken);

    public async Task<IReadOnlyList<DocumentRecordDto>> SearchRecordsAsync(string entitySet, string? search, CancellationToken cancellationToken = default) =>
        await GetAsync<DocumentRecordDto[]>($"{Root}/sets/{Uri.EscapeDataString(entitySet)}/records?{Query("search", search).TrimStart('&')}", cancellationToken);

    public Task<DocumentOptionsDto> GetDocumentOptionsAsync(string entitySet, CancellationToken cancellationToken = default) =>
        GetAsync<DocumentOptionsDto>($"{Documents}/{Uri.EscapeDataString(entitySet)}", cancellationToken);

    public async Task<DocumentFile> DownloadDocumentAsync(string entitySet, string key, string? template, ExportFileFormat format, CancellationToken cancellationToken = default)
    {
        using var response = await SendContentAsync(HttpMethod.Get,
            $"{Documents}/{Uri.EscapeDataString(entitySet)}/{Uri.EscapeDataString(key)}?format={Name(format)}{Query("template", template)}", null, cancellationToken);
        return await FileAsync(response, cancellationToken);
    }

    public async Task<DocumentFile> DownloadDocumentsAsync(string entitySet, DocumentsRequest request, CancellationToken cancellationToken = default)
    {
        using var response = await SendCoreAsync(HttpMethod.Post, $"{Documents}/{Uri.EscapeDataString(entitySet)}", request, cancellationToken);
        return await FileAsync(response, cancellationToken);
    }

    private const string Documents = "api/v1/documents";

    private static string Name(ExportFileFormat format) => format.ToString().ToLowerInvariant();

    private static string Query(string name, string? value) => string.IsNullOrWhiteSpace(value) ? string.Empty : $"&{name}={Uri.EscapeDataString(value)}";

    private static async Task<DocumentFile> FileAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var disposition = response.Content.Headers.ContentDisposition;
        var name = disposition?.FileNameStar ?? disposition?.FileName?.Trim('"') ?? "document";
        return new DocumentFile(name, response.Content.Headers.ContentType?.MediaType ?? "application/octet-stream", await response.Content.ReadAsByteArrayAsync(cancellationToken));
    }
}
