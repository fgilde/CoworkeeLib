using System.Text.Json;
using System.Text.RegularExpressions;
using Coworkee.Contracts.Pdf;
using Coworkee.Mailing;
using FluentValidation;

namespace Coworkee.Pdf;

internal sealed class SavePdfTemplateRequestValidator : AbstractValidator<SavePdfTemplateRequest>
{
    public SavePdfTemplateRequestValidator()
    {
        // every message an own text: the client translates it
        RuleFor(t => t.DisplayName).NotEmpty().WithMessage("Enter a name.").MaximumLength(SavePdfTemplateRequest.DisplayNameLength).WithMessage("The name is too long.");
        RuleFor(t => t.Kind).IsInEnum().WithMessage("Choose document or list.");
        RuleFor(t => t.EntitySet).MaximumLength(SavePdfTemplateRequest.EntitySetLength).WithMessage("The data set name is too long.");
        RuleFor(t => t.Body).NotEmpty().WithMessage("The body is empty.").MaximumLength(SavePdfTemplateRequest.BodyLength).WithMessage("The body is too long.");
        RuleFor(t => t.Header).MaximumLength(SavePdfTemplateRequest.HeaderLength).WithMessage("The header is too long.");
        RuleFor(t => t.Footer).MaximumLength(SavePdfTemplateRequest.HeaderLength).WithMessage("The footer is too long.");
        RuleFor(t => t.SampleData).MaximumLength(SavePdfTemplateRequest.SampleDataLength).WithMessage("The test data is too long.")
            .Must(IsObject).When(t => !string.IsNullOrWhiteSpace(t.SampleData)).WithMessage("The test data must be a JSON object.");
        RuleFor(t => t.Page!.Paper).IsInEnum().When(t => t.Page is not null).WithMessage("Choose a paper size.");
        RuleFor(t => t.Page).Must(p => p is null || new[] { p.MarginTop, p.MarginBottom, p.MarginLeft, p.MarginRight }.All(m => m is >= 0 and <= PdfPageSettings.MaxMargin))
            .WithMessage($"Margins are between 0 and {PdfPageSettings.MaxMargin} mm.");
        RuleFor(t => t).Custom((t, context) =>
        {
            foreach (var error in TemplateScript.Errors("body", t.Body).Concat(TemplateScript.Errors("header", t.Header)).Concat(TemplateScript.Errors("footer", t.Footer)))
            {
                context.AddFailure(nameof(SavePdfTemplateRequest.Body), error);
            }
        });
    }

    private static bool IsObject(string? json)
    {
        try
        {
            using var document = JsonDocument.Parse(json!);
            return document.RootElement.ValueKind == JsonValueKind.Object;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}

internal sealed partial class SavePdfTemplateValidator : AbstractValidator<SavePdfTemplateCommand>
{
    public SavePdfTemplateValidator()
    {
        RuleFor(c => c.Key).NotEmpty().WithMessage("Enter a key.").MaximumLength(SavePdfTemplateRequest.KeyLength).WithMessage("The key is too long.")
            .Must(k => KeyPattern().IsMatch(k ?? string.Empty)).WithMessage("Use letters, digits, dots, hyphens and underscores for the key (e.g. Sales.Invoice).");
        RuleFor(c => c.Template).NotNull().SetValidator(new SavePdfTemplateRequestValidator());
    }

    [GeneratedRegex(SavePdfTemplateRequest.KeyPattern)]
    private static partial Regex KeyPattern();
}

internal sealed class PreviewPdfTemplateValidator : AbstractValidator<PreviewPdfTemplateQuery>
{
    public PreviewPdfTemplateValidator()
    {
        RuleFor(q => q.Template).NotNull().SetValidator(new SavePdfTemplateRequestValidator());
        RuleFor(q => q.Format).Must(Coworkee.OData.Transfer.DataExport.FromTemplate).WithMessage("Choose PDF, Word or HTML.");
    }
}
