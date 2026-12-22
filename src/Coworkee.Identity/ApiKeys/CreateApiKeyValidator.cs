using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Net;
using Coworkee.Contracts.Widgets;
using FluentValidation;

namespace Coworkee.Identity.ApiKeys;

internal sealed class CreateApiKeyValidator : AbstractValidator<CreateApiKey>
{
    public CreateApiKeyValidator()
    {
        RuleFor(c => c.Key.Name).NotEmpty().MaximumLength(ApiKeyLimits.Name);
        RuleFor(c => c.Key.Description).MaximumLength(ApiKeyLimits.Description);
        RuleFor(c => c.Key.Scopes).NotEmpty().Must(s => s.Count <= 500);
        RuleFor(c => c.Key.Kind).IsInEnum();

        // a publishable key sits in public pages: it works only on the sites named, a personal key has no origin to check
        RuleFor(c => c.Key.Origins)
            .Must(o => o is { Count: > 0 and <= ApiKeyLimits.Origins }).When(c => c.Key.Kind == ApiKeyKind.Publishable)
            .WithMessage($"Name between 1 and {ApiKeyLimits.Origins} sites the key works on.");
        RuleFor(c => c.Key.Origins).Must(o => o is not { Count: > 0 }).When(c => c.Key.Kind != ApiKeyKind.Publishable)
            .WithMessage("Only publishable keys have origins.");
        // oversized lists are refused by their count rule, without reading each entry
        RuleForEach(c => c.Key.Origins).Must(o => WidgetOrigin.Normalize(o) is { Length: <= ApiKeyLimits.Origin })
            .When(c => c.Key.Origins is not { Count: > ApiKeyLimits.Origins })
            .WithMessage("'{PropertyValue}' is no site address like https://shop.example.com.");

        RuleFor(c => c.Key.GroupIds).Must(g => g is not { Count: > ApiKeyLimits.Groups }).WithMessage($"Pick at most {ApiKeyLimits.Groups} groups.");
        RuleFor(c => c.Key.AllowedIpRanges).Must(r => r is not { Count: > ApiKeyLimits.IpRanges })
            .WithMessage($"Name at most {ApiKeyLimits.IpRanges} addresses or ranges.");
        RuleForEach(c => c.Key.AllowedIpRanges).Must(r => IpRange.TryParse(r, out _))
            .When(c => c.Key.AllowedIpRanges is not { Count: > ApiKeyLimits.IpRanges })
            .WithMessage("'{PropertyValue}' is no IP address or range like 203.0.113.0/24.");
    }
}
