using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.Localization;
using Coworkee.Core.Results;
using Coworkee.Localization.Features.Languages;
using Coworkee.Localization.MachineTranslation;
using FluentValidation;

namespace Coworkee.Localization.Features.Texts;

/// <summary>Whether texts can be machine translated: the translation settings name a configured service (an AI model or another one).</summary>
[AiTool(Exclude = true)]
[NoPermissionRequired("Says only whether the user may translate: a translation service is configured and he holds Localization.Translate.")]
public sealed record GetTranslationAvailableQuery : IQuery<Result<TranslationAvailableDto>>;

/// <summary>
/// One text a user typed, machine translated into other languages with the app's translation service, for the inputs of texts per language
/// (titles, descriptions). Only the text of the request goes to the service; nothing is stored.
/// </summary>
[AiTool(Exclude = true)]
[RequiresPermission(LocalizationPermissions.Translate)]
public sealed record TranslateTextQuery(TranslateTextRequest Request) : IQuery<Result<TranslatedTextDto>>;

internal sealed class TranslateTextValidator : AbstractValidator<TranslateTextQuery>
{
    public const int MostCharacters = 2000;

    public const int MostLanguages = 30;

    /// <summary>Characters sent to the service per request: the text times the languages it goes into.</summary>
    public const int MostTotal = 10_000;

    public TranslateTextValidator()
    {
        RuleFor(q => q.Request.Text).NotEmpty().MaximumLength(MostCharacters);
        RuleFor(q => q.Request.From).NotEmpty().MaximumLength(20);
        RuleFor(q => q.Request.To).NotEmpty().Must(to => to.Count <= MostLanguages).WithMessage($"At most {MostLanguages} languages at once.");
        RuleForEach(q => q.Request.To).NotEmpty().MaximumLength(20);
        RuleFor(q => q.Request).Must(r => (r.Text?.Length ?? 0) * (r.To?.Count ?? 0) <= MostTotal)
            .WithMessage($"At most {MostTotal} characters at once (the text times its languages).").WithName("Text");
    }
}

internal sealed class TranslateTextHandler(TextTranslator translator, IPermissionChecker permissions, IDispatcher dispatcher)
    : IHandler<GetTranslationAvailableQuery, Result<TranslationAvailableDto>>,
      IHandler<TranslateTextQuery, Result<TranslatedTextDto>>
{
    public async Task<Result<TranslationAvailableDto>> HandleAsync(GetTranslationAvailableQuery query, CancellationToken cancellationToken) =>
        new TranslationAvailableDto(await permissions.IsGrantedAsync(LocalizationPermissions.Translate, cancellationToken) && await translator.IsAvailableAsync(cancellationToken));

    public async Task<Result<TranslatedTextDto>> HandleAsync(TranslateTextQuery query, CancellationToken cancellationToken)
    {
        var request = query.Request;
        // only the languages of the app: a free code would reach the service (and the prompt of an AI) as it is
        var languages = await dispatcher.SendAsync(new GetLanguagesQuery(), cancellationToken);
        if (!languages.IsSuccess)
        {
            return languages.Error!;
        }

        var known = languages.Value.Select(l => l.Culture).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (request.To.Prepend(request.From).FirstOrDefault(c => !known.Contains(c)) is { } unknown)
        {
            return Error.Validation("To", $"'{unknown}' is no language of the app.");
        }

        var texts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var to in request.To.Distinct(StringComparer.OrdinalIgnoreCase).Where(to => !string.Equals(to, request.From, StringComparison.OrdinalIgnoreCase)))
        {
            if ((await translator.TranslateAsync([request.Text], request.From, to, cancellationToken)).TryGetValue(request.Text, out var translated))
            {
                texts[to] = translated;
            }
        }

        return new TranslatedTextDto(texts);
    }
}
