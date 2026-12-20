using Coworkee.Contracts.DynamicEntities;
using Coworkee.DynamicEntities.Domain;
using FluentValidation;

namespace Coworkee.DynamicEntities.ValueLists;

// sizes only: names and what collides are the handler's answer, with a code of its own

internal static class TitleRules
{
    public const int TitleLength = 200;

    public static void Titles<T>(this IRuleBuilder<T, IReadOnlyDictionary<string, string>?> rule) =>
        rule.Must(titles => titles is null || titles.All(t => t.Key is { Length: > 0 and <= 20 } && t.Value is { Length: <= TitleLength }))
            .WithMessage($"A title is at most {TitleLength} characters long, in a language.");
}

internal sealed class ValueListRequestValidator : AbstractValidator<ValueListRequest>
{
    public ValueListRequestValidator()
    {
        RuleFor(r => r.Key).NotEmpty().MaximumLength(DynamicValueList.KeyLength);
        RuleFor(r => r.Titles).NotNull().Titles();
        RuleFor(r => r.Attributes).NotNull().Must(a => a is null || a.Count <= DynamicValueList.MostAttributes).WithMessage($"A value list has at most {DynamicValueList.MostAttributes} attributes.");
        RuleForEach(r => r.Attributes).NotNull().ChildRules(a =>
        {
            a.RuleFor(x => x.Name).NotEmpty().MaximumLength(DynamicValueList.KeyLength);
            a.RuleFor(x => x.TargetProperty).MaximumLength(DynamicValueList.KeyLength);
            a.RuleFor(x => x.Titles).Titles();
        });
    }
}

internal sealed class CreateValueListValidator : AbstractValidator<CreateValueListCommand>
{
    public CreateValueListValidator() => RuleFor(c => c.Request).NotNull().SetValidator(new ValueListRequestValidator());
}

internal sealed class UpdateValueListValidator : AbstractValidator<UpdateValueListCommand>
{
    public UpdateValueListValidator()
    {
        RuleFor(c => c.Key).NotEmpty();
        RuleFor(c => c.Request).NotNull().SetValidator(new ValueListRequestValidator());
    }
}

internal sealed class DeleteValueListValidator : AbstractValidator<DeleteValueListCommand>
{
    public DeleteValueListValidator() => RuleFor(c => c.Key).NotEmpty();
}

internal sealed class ListValuesValidator : AbstractValidator<ListValuesQuery>
{
    public ListValuesValidator() => RuleFor(c => c.Key).NotEmpty();
}

internal sealed class ListValueRequestValidator : AbstractValidator<ListValueRequest>
{
    public const int AttributesLength = 100_000;

    public ListValueRequestValidator()
    {
        RuleFor(r => r.Label).NotEmpty().MaximumLength(DynamicListValue.LabelLength).Must(l => l is null || l.Trim().Length > 0).WithMessage("A value has a label.");
        RuleFor(r => r.Titles).Titles();
        RuleFor(r => r.Aliases).Must(a => a is null || (a.Count <= DynamicListValue.MostAliases && a.All(x => x is { Length: <= DynamicListValue.LabelLength })))
            .WithMessage($"A value has at most {DynamicListValue.MostAliases} aliases of {DynamicListValue.LabelLength} characters.");
        RuleFor(r => r.Attributes).Must(a => a is null || (a.Count <= DynamicValueList.MostAttributes && a.Sum(x => x.Value.GetRawText().Length) <= AttributesLength))
            .WithMessage("The attributes of the value are too large.");
    }
}

internal sealed class CreateListValueValidator : AbstractValidator<CreateListValueCommand>
{
    public CreateListValueValidator()
    {
        RuleFor(c => c.Key).NotEmpty();
        RuleFor(c => c.Request).NotNull().SetValidator(new ListValueRequestValidator());
    }
}

internal sealed class UpdateListValueValidator : AbstractValidator<UpdateListValueCommand>
{
    public UpdateListValueValidator()
    {
        RuleFor(c => c.Key).NotEmpty();
        RuleFor(c => c.Request).NotNull().SetValidator(new ListValueRequestValidator());
    }
}

internal sealed class DeleteListValueValidator : AbstractValidator<DeleteListValueCommand>
{
    public DeleteListValueValidator() => RuleFor(c => c.Key).NotEmpty();
}

internal sealed class ConstantRequestValidator : AbstractValidator<ConstantRequest>
{
    public ConstantRequestValidator()
    {
        RuleFor(r => r.Name).NotEmpty().MaximumLength(DynamicConstant.NameLength);
        RuleFor(r => r.Description).MaximumLength(DynamicConstant.DescriptionLength);
        RuleFor(r => r.Values).NotNull().Must(v => v is null || v.Count <= DynamicConstant.MostPeriods).WithMessage($"A constant has at most {DynamicConstant.MostPeriods} periods.");
        RuleForEach(r => r.Values).Must(v => v is null || (v.Value.ValueKind != System.Text.Json.JsonValueKind.Undefined && v.Value.GetRawText().Length <= TitleRules.TitleLength * 5))
            .WithMessage("A period of a constant has a value, and it is not too large.");
    }
}

internal sealed class CreateConstantValidator : AbstractValidator<CreateConstantCommand>
{
    public CreateConstantValidator() => RuleFor(c => c.Request).NotNull().SetValidator(new ConstantRequestValidator());
}

internal sealed class UpdateConstantValidator : AbstractValidator<UpdateConstantCommand>
{
    public UpdateConstantValidator() => RuleFor(c => c.Request).NotNull().SetValidator(new ConstantRequestValidator());
}
