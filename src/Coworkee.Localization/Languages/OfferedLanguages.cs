using Coworkee.Application.Localization;
using Coworkee.Application.Messaging;
using Coworkee.Localization.Features.Languages;

namespace Coworkee.Localization.Languages;

/// <summary>The enabled languages of the Languages page (or the shipped ones without any there), each named in its own language.</summary>
internal sealed class OfferedLanguages(IDispatcher dispatcher) : IOfferedLanguages
{
    public async Task<IReadOnlyList<OfferedLanguage>> GetAsync(CancellationToken cancellationToken)
    {
        var languages = await dispatcher.SendAsync(new GetLanguagesQuery(), cancellationToken);
        return languages.IsSuccess ? OfferedLanguage.For(languages.Value.Select(l => l.Culture)) : [];
    }
}
