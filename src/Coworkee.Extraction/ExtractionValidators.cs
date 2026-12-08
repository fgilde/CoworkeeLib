using System.Text.Json;
using FluentValidation;

namespace Coworkee.Extraction;

internal sealed class StartDocumentExtractionValidator : AbstractValidator<StartDocumentExtractionCommand>
{
    public StartDocumentExtractionValidator()
    {
        RuleFor(c => c.Source).NotNull().SetValidator(new DocumentSourceValidator());
        RuleFor(c => c.SchemaKey).NotEmpty().MaximumLength(ExtractionLimits.SchemaKey);
        RuleFor(c => c.Schema!.Problem()).Null().When(c => c.Schema is not null).WithName("Schema");
        RuleFor(c => c.Options!.Instructions).MaximumLength(4000).When(c => c.Options is not null);
    }
}

internal sealed class SaveExtractionCorrectionsValidator : AbstractValidator<SaveExtractionCorrectionsCommand>
{
    public SaveExtractionCorrectionsValidator()
    {
        RuleFor(c => c.Source).NotNull().SetValidator(new DocumentSourceValidator());
        RuleFor(c => c.SchemaKey).NotEmpty().MaximumLength(ExtractionLimits.SchemaKey);
        RuleFor(c => c.Values).Must(v => v.ValueKind == JsonValueKind.Object).WithMessage("The corrected values must be an object.")
            .Must(v => v.ValueKind != JsonValueKind.Object || v.GetRawText().Length <= ExtractionLimits.Corrections).WithMessage("The corrected values are too large.");
    }
}

internal sealed class ExtractDocumentValidator : AbstractValidator<ExtractDocumentQuery>
{
    public ExtractDocumentValidator()
    {
        RuleFor(c => c.Source).NotNull().SetValidator(new DocumentSourceValidator());
        RuleFor(c => c.Schema).NotNull();
        RuleFor(c => c.Schema.Problem()).Null().When(c => c.Schema is not null).WithName("Schema");
    }
}

internal sealed class DocumentSourceValidator : AbstractValidator<DocumentSource>
{
    public DocumentSourceValidator()
    {
        RuleFor(s => s.Kind).NotEmpty().MaximumLength(ExtractionLimits.Kind);
        RuleFor(s => s.Id).NotEmpty().MaximumLength(ExtractionLimits.SourceId);
    }
}
