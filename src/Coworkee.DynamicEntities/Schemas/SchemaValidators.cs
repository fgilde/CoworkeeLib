using Coworkee.Contracts.DynamicEntities;
using Coworkee.DynamicEntities.Domain;
using FluentValidation;

namespace Coworkee.DynamicEntities.Schemas;

// sizes only: what a name may be and what collides is the rules' answer (DynamicDefinitionRules), with a code of its own

internal sealed class SchemaRequestValidator : AbstractValidator<SchemaRequest>
{
    public const int TitleLength = 200;

    public const int ListDefaultsLength = 20_000;

    public const int Tenants = 1000;

    /// <summary>The literal segments beside <c>{key}</c> under <c>/api/v1/dynamic-schemas</c>.</summary>
    private static readonly string[] Routes = ["Export", "Import", "Jobs"];

    public SchemaRequestValidator()
    {
        RuleFor(r => r.Key).NotEmpty().MaximumLength(DynamicSchema.KeyLength)
            .Must(key => !Routes.Contains(key, StringComparer.OrdinalIgnoreCase)).WithMessage("This key is a route of the schema administration.");
        RuleFor(r => r.EntitySet).NotEmpty().MaximumLength(DynamicSchema.KeyLength);
        RuleFor(r => r.Titles).NotNull();
        RuleForEach(r => r.Titles).Must(title => title.Key is { Length: > 0 and <= 20 } && title.Value is { Length: <= TitleLength })
            .WithMessage($"A title is at most {TitleLength} characters long, in a language.");
        RuleFor(r => r.Icon).MaximumLength(DynamicSchema.IconLength);
        RuleFor(r => r.DisplayTemplate).MaximumLength(DynamicSchema.DisplayTemplateLength);
        RuleFor(r => r.Feature).MaximumLength(DynamicSchema.FeatureLength);
        RuleFor(r => r.ListDefaults).Must(list => list is null || list.Value.GetRawText().Length <= ListDefaultsLength).WithMessage("The list defaults are too large.");
        RuleFor(r => r.TenantIds).Must(ids => ids is null || ids.Count <= Tenants).WithMessage($"A schema names at most {Tenants} tenants.");
    }
}

internal sealed class CreateSchemaValidator : AbstractValidator<CreateSchemaCommand>
{
    public CreateSchemaValidator() => RuleFor(c => c.Request).NotNull().SetValidator(new SchemaRequestValidator());
}

internal sealed class UpdateSchemaValidator : AbstractValidator<UpdateSchemaCommand>
{
    public UpdateSchemaValidator()
    {
        RuleFor(c => c.Key).NotEmpty();
        RuleFor(c => c.Request).NotNull().SetValidator(new SchemaRequestValidator());
    }
}

internal sealed class SaveDraftValidator : AbstractValidator<SaveDraftCommand>
{
    public const int Properties = 500;

    public const int Groups = 100;

    public SaveDraftValidator()
    {
        RuleFor(c => c.Key).NotEmpty();
        RuleFor(c => c.Draft).NotNull();
        RuleFor(c => c.Draft.Properties).Must(p => p is null || p.Count <= Properties).When(c => c.Draft is not null).WithMessage($"A schema has at most {Properties} properties.");
        RuleFor(c => c.Draft.Groups).Must(g => g is null || g.Count <= Groups).When(c => c.Draft is not null).WithMessage($"A schema has at most {Groups} groups.");
    }
}

internal sealed class PublishSchemaValidator : AbstractValidator<PublishSchemaCommand>
{
    public PublishSchemaValidator()
    {
        RuleFor(c => c.Key).NotEmpty();
        RuleFor(c => c.Note).MaximumLength(DynamicSchemaVersion.NoteLength);
        RuleFor(c => c.Convert).NotNull();
    }
}

internal sealed class RemoveColumnsValidator : AbstractValidator<RemoveColumnsCommand>
{
    public RemoveColumnsValidator()
    {
        RuleFor(c => c.Key).NotEmpty();
        RuleFor(c => c.ColumnIds).NotEmpty();
    }
}

internal sealed class ImportSchemasValidator : AbstractValidator<ImportSchemasCommand>
{
    public const int Length = 10_000_000;

    public ImportSchemasValidator() => RuleFor(c => c.Json).NotEmpty().MaximumLength(Length);
}
