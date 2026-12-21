using Coworkee.Contracts.Localization;

namespace Coworkee.Client.Blazor.Localization;

public interface ILocalizationApi
{
    Task<IReadOnlyList<LanguageDto>> GetLanguagesAsync(bool includeDisabled = false, CancellationToken cancellationToken = default);

    Task<TextsDto> GetTextsAsync(string culture, CancellationToken cancellationToken = default);

    Task ReportMissingAsync(IReadOnlyList<string> keys, CancellationToken cancellationToken = default);

    Task<LanguageDto> SaveLanguageAsync(Guid? id, AddEditLanguageRequest request, CancellationToken cancellationToken = default);

    Task DeleteLanguagesAsync(IReadOnlyList<Guid> ids, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<TranslationRowDto>> GetTranslationRowsAsync(string culture, CancellationToken cancellationToken = default);

    Task SetTranslationAsync(SetTranslationRequest request, CancellationToken cancellationToken = default);

    Task<LanguageSwitchDto> SetLanguageEnabledAsync(string culture, bool enabled, CancellationToken cancellationToken = default);

    Task<TranslateMissingDto> TranslateMissingAsync(string culture, CancellationToken cancellationToken = default);

    /// <summary>Whether texts can be machine translated (<see cref="TranslateAsync"/>); false where the API does not say.</summary>
    Task<bool> CanTranslateAsync(CancellationToken cancellationToken = default) => Task.FromResult(false);

    /// <summary>A typed text in other languages, by language; what the service did not translate is missing.</summary>
    Task<IReadOnlyDictionary<string, string>> TranslateAsync(string text, string from, IReadOnlyList<string> to, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyDictionary<string, string>>(new Dictionary<string, string>());
}
