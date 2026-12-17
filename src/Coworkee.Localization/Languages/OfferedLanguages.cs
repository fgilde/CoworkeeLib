using Coworkee.Application.Localization;
using Coworkee.Infrastructure.Persistence;
using Coworkee.Localization.Features.Languages;
using Microsoft.Extensions.Options;

namespace Coworkee.Localization.Languages;

/// <summary>The enabled languages of the Languages page (or the shipped ones without any there), each named in its own language.</summary>
internal sealed class OfferedLanguages(CoworkeeDbContext db, IOptions<LocalizationOptions> options) : IOfferedLanguages
{
    // the handler directly: hosts with CoworkeeTextsModule alone (the auth server) have no localization requests
    public async Task<IReadOnlyList<OfferedLanguage>> GetAsync(CancellationToken cancellationToken)
    {
        var languages = await new GetLanguagesHandler(db, options).HandleAsync(new GetLanguagesQuery(), cancellationToken);
        return languages.IsSuccess ? OfferedLanguage.For(languages.Value.Select(l => l.Culture)) : [];
    }
}
