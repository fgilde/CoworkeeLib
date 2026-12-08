using Coworkee.Contracts.Pdf;

namespace Coworkee.Client.Blazor.Pdf;

/// <summary>PDF templates and whether PDFs are rendered (<c>/api/v1/pdf</c>, Coworkee.Pdf).</summary>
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

    /// <summary>The PDF of the template with its test data.</summary>
    Task<byte[]> PreviewAsync(SavePdfTemplateRequest template, CancellationToken cancellationToken = default);
}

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

    public Task<byte[]> PreviewAsync(SavePdfTemplateRequest template, CancellationToken cancellationToken = default) =>
        SendAsync<byte[]>(HttpMethod.Post, $"{Root}/templates/preview", template, cancellationToken);
}
