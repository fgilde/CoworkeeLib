using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.Localization;
using Coworkee.Core.Results;
using Coworkee.Localization.MachineTranslation;
using FluentValidation;

namespace Coworkee.Localization.Features.Texts;

/// <summary>Whether texts can be machine translated: the translation settings name a configured service (an AI model or another one).</summary>
[AiTool(Exclude = true)]
[NoPermissionRequired("Says only whether a translation service is configured; every signed-in user may see the button that uses it.")]
public sealed record GetTranslationAvailableQuery : IQuery<Result<TranslationAvailableDto>>;

/// <summary>
/// One text a user typed, machine translated into other languages with the app's translation service, for the inputs of texts per language
/// (titles, descriptions). Only the text of the request goes to the service; nothing is stored.
/// </summary>
[AiTool(Exclude = true)]
[NoPermissionRequired("Translates only what the user typed, at most 2000 characters into at most 30 languages; it reads and stores nothing of the app.")]
public sealed record TranslateTextQuery(TranslateTextRequest Request) : IQuery<Result<TranslatedTextDto>>;

internal sealed class TranslateTextValidator : AbstractValidator<TranslateTextQuery>
{
    public const int MostCharacters = 2000;

    public const int MostLanguages = 30;

    public TranslateTextValidator()
    {
        RuleFor(q => q.Request.Text).NotEmpty().MaximumLength(MostCharacters);
        RuleFor(q => q.Request.From).NotEmpty().MaximumLength(20);
        RuleFor(q => q.Request.To).NotEmpty().Must(to => to.Count <= MostLanguages).WithMessage($"At most {MostLanguages} languages at once.");
        RuleForEach(q => q.Request.To).NotEmpty().MaximumLength(20);
    }
}

internal sealed class TranslateTextHandler(TextTranslator translator)
    : IHandler<GetTranslationAvailableQuery, Result<TranslationAvailableDto>>,
      IHandler<TranslateTextQuery, Result<TranslatedTextDto>>
{
    public async Task<Result<TranslationAvailableDto>> HandleAsync(GetTranslationAvailableQuery query, CancellationToken cancellationToken) =>
        new TranslationAvailableDto(await translator.IsAvailableAsync(cancellationToken));

    public async Task<Result<TranslatedTextDto>> HandleAsync(TranslateTextQuery query, CancellationToken cancellationToken)
    {
        var request = query.Request;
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
