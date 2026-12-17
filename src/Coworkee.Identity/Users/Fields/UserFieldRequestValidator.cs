using Coworkee.Contracts.Identity;
using FluentValidation;

namespace Coworkee.Identity.Users.Fields;

/// <summary>The rules of a field from the admin page; every message is a fixed English text the client translates.</summary>
internal sealed class UserFieldRequestValidator : AbstractValidator<UserFieldRequest>
{
    internal const string ControlCharacters = "No line breaks or other control characters.";

    public UserFieldRequestValidator()
    {
        RuleFor(r => r.Key).Must(UserFieldRules.IsValidKey).WithMessage("The key is camelCase: a lower-case letter, then 1 to 49 letters or digits.")
            .Must(k => !UserFieldKeys.Reserved.Contains(k)).WithMessage("This key is a column of the users already; choose another key.");
        RuleFor(r => r.Label).NotEmpty().WithMessage("Enter a label.").MaximumLength(200).WithMessage("The text is too long.")
            .Must(NoControlCharacters).WithMessage(ControlCharacters);
        RuleFor(r => r.Description).MaximumLength(500).WithMessage("The text is too long.").Must(NoControlCharacters).WithMessage(ControlCharacters);
        RuleFor(r => r.Type).IsInEnum().WithMessage("Choose a type.");
        RuleFor(r => r.Registration).IsInEnum().WithMessage("Choose what the registration asks.");
        RuleFor(r => r.Step).IsInEnum().WithMessage("Choose a step.");
        RuleFor(r => r.Profile).IsInEnum().WithMessage("Choose what users do on their profile.");
        RuleFor(r => r.MaxLength).InclusiveBetween(1, 4000).WithMessage("The maximum length is 1 to 4000 characters.")
            .When(r => r.MaxLength is not null && IsText(r.Type));
        RuleFor(r => r.MaxLength).Null().WithMessage("Only text fields have a maximum length.").When(r => !IsText(r.Type));
        RuleFor(r => r).Must(r => r.Min is null || r.Max is null || r.Min <= r.Max).WithName(nameof(UserFieldRequest.Min))
            .WithMessage("The minimum is at most the maximum.").When(r => r.Type == UserFieldType.Number);
        When(r => r.Type == UserFieldType.Choice, () =>
        {
            RuleFor(r => r.Choices).Must(c => c is { Count: >= 1 and <= 100 }).WithMessage("Offer 1 to 100 choices.");
            RuleFor(r => r.Choices).Must(c => c is null || c.Select(x => x.Value).Distinct(StringComparer.Ordinal).Count() == c.Count)
                .WithMessage("Every choice needs a value of its own.");
            RuleForEach(r => r.Choices).Must(c => !string.IsNullOrWhiteSpace(c.Value) && c.Value.Length <= 100 && NoControlCharacters(c.Value))
                .WithMessage("A choice's value has 1 to 100 characters.")
                .Must(c => !string.IsNullOrWhiteSpace(c.Label) && c.Label.Length <= 200 && NoControlCharacters(c.Label))
                .WithMessage("A choice's label has 1 to 200 characters.");
        });
        RuleFor(r => r.Claim).Must(c => string.IsNullOrEmpty(c) || UserFieldRules.IsValidClaim(c))
            .WithMessage("The claim has 2 to 50 lower-case letters, digits and underscores and is none the tokens have already.");
        RuleFor(r => r.Link).Must(IsLink).WithMessage("The link is an address of this app (/terms) or an absolute https address.");
        RuleFor(r => r.Version).GreaterThanOrEqualTo(1).WithMessage("The version is 1 or more.").When(r => r.Type == UserFieldType.Consent);
    }

    internal static bool NoControlCharacters(string? value) => value is null || !value.Any(char.IsControl);

    private static bool IsText(UserFieldType type) => new UserFieldDefinition("x", "x", type).IsText;

    private static bool IsLink(string? link) =>
        string.IsNullOrWhiteSpace(link)
        // browsers read "/\host" like "//host": both leave the app
        || (link.StartsWith('/') && !(link.Length > 1 && link[1] is '/' or '\\') && NoControlCharacters(link) && link.Length <= 500)
        || (link.Length <= 500 && Uri.TryCreate(link, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps);

    /// <summary>The claim is not taken by another active field.</summary>
    internal static async Task<bool> ClaimFreeAsync(UserFieldCatalog catalog, string key, string? claim, CancellationToken cancellationToken) =>
        string.IsNullOrWhiteSpace(claim)
        || !(await catalog.GetAsync(cancellationToken)).Active.Any(f => !f.Key.Equals(key, StringComparison.OrdinalIgnoreCase) && f.Claim == claim.Trim());
}

internal sealed class CreateUserFieldValidator : AbstractValidator<CreateUserField>
{
    public CreateUserFieldValidator(UserFieldCatalog catalog)
    {
        RuleFor(c => c.Field).NotNull().WithMessage("The user field is missing.").SetValidator(new UserFieldRequestValidator());
        RuleFor(c => c.Field.Claim).MustAsync((c, claim, ct) => UserFieldRequestValidator.ClaimFreeAsync(catalog, c.Field.Key, claim, ct))
            .WithMessage("Another user field has this claim.").When(c => c.Field is not null);
    }
}

internal sealed class UpdateUserFieldValidator : AbstractValidator<UpdateUserField>
{
    public UpdateUserFieldValidator(UserFieldCatalog catalog)
    {
        RuleFor(c => c.Field).NotNull().WithMessage("The user field is missing.").SetValidator(new UserFieldRequestValidator());
        RuleFor(c => c.Field.Claim).MustAsync((c, claim, ct) => UserFieldRequestValidator.ClaimFreeAsync(catalog, c.Key, claim, ct))
            .WithMessage("Another user field has this claim.").When(c => c.Field is not null);
    }
}
