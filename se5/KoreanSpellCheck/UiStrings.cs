using System.Collections.Concurrent;
using System.Globalization;
using SubtitleEdit.Plugins.Shared;

namespace SubtitleEdit.Plugins.KoreanSpellCheck;

/// <summary>
/// The plugin's UI text, read from the embedded <c>Localization/*.json</c> resources through
/// <see cref="PluginText"/>. Missing or blank translations fall back to English.
/// </summary>
internal sealed class UiStrings
{
    internal const string PluginAuthor = "@12si27";
    internal const string KiwiLicense = "Apache 2.0";
    internal const string KiwiCreditFormat = ") · Kiwi {0} (";
    internal const string CsvFileType = "CSV";
    internal const string JsonFileType = "JSON";

    private static readonly ConcurrentDictionary<string, UiStrings> Cache = new(StringComparer.OrdinalIgnoreCase);
    private readonly PluginText _text;

    private UiStrings(PluginText text) => _text = text;

    public string Title => Get(nameof(Title));
    public string LoadingModel => Get(nameof(LoadingModel));
    public string LanguageWarningTitle => Get(nameof(LanguageWarningTitle));
    public string LanguageWarningMessage => Get(nameof(LanguageWarningMessage));
    public string Continue => Get(nameof(Continue));
    public string EditHint => Get(nameof(EditHint));
    public string EditSuggestedText => Get(nameof(EditSuggestedText));
    public string BuiltInDictionary => Get(nameof(BuiltInDictionary));
    public string CustomDictionary => Get(nameof(CustomDictionary));
    public string Import => Get(nameof(Import));
    public string Export => Get(nameof(Export));
    public string NewEntry => Get(nameof(NewEntry));
    public string ActionLabel => Get(nameof(ActionLabel));
    public string Exclude => Get(nameof(Exclude));
    public string Replace => Get(nameof(Replace));
    public string Expression => Get(nameof(Expression));
    public string Replacement => Get(nameof(Replacement));
    public string CorrectionType => Get(nameof(CorrectionType));
    public string OptionalReason => Get(nameof(OptionalReason));
    public string SaveEntry => Get(nameof(SaveEntry));
    public string Save => Get(nameof(Save));
    public string DiscardDictionaryPrompt => Get(nameof(DiscardDictionaryPrompt));
    public string DiscardChanges => Get(nameof(DiscardChanges));
    public string Delete => Get(nameof(Delete));
    public string InvalidExpressions => Get(nameof(InvalidExpressions));
    public string DuplicateExpression => Get(nameof(DuplicateExpression));
    public string ImportDictionaryTitle => Get(nameof(ImportDictionaryTitle));
    public string NoNewEntries => Get(nameof(NoNewEntries));
    public string InvalidDictionaryFile => Get(nameof(InvalidDictionaryFile));
    public string ExportDictionaryTitle => Get(nameof(ExportDictionaryTitle));
    public string DeleteEntryFormat => Get(nameof(DeleteEntryFormat));
    public string RulesInUseFormat => Get(nameof(RulesInUseFormat));
    public string ApplyDictionary => Get(nameof(ApplyDictionary));
    public string ManageDictionary => Get(nameof(ManageDictionary));
    public string MissingDefaultDictionary => Get(nameof(MissingDefaultDictionary));
    public string InvalidDefaultDictionary => Get(nameof(InvalidDefaultDictionary));
    public string InvalidDictionary => Get(nameof(InvalidDictionary));
    public string AddDictionaryExclusionFormat => Get(nameof(AddDictionaryExclusionFormat));
    public string ExcludeAmbiguous => Get(nameof(ExcludeAmbiguous));
    public string ExportCsv => Get(nameof(ExportCsv));
    public string ExportCsvTitle => Get(nameof(ExportCsvTitle));
    public string CsvExportFailedFormat => Get(nameof(CsvExportFailedFormat));
    public string CreditPluginBy => Get(nameof(CreditPluginBy));
    public string SelectAll => Get(nameof(SelectAll));
    public string Suggestions => Get(nameof(Suggestions));
    public string FilterAll => Get(nameof(FilterAll));
    public string ColumnKind => Get(nameof(ColumnKind));
    public string ColumnOriginal => Get(nameof(ColumnOriginal));
    public string ColumnSuggestion => Get(nameof(ColumnSuggestion));
    public string NoSubtitlesStatus => Get(nameof(NoSubtitlesStatus));
    public string NoSubtitlesTitle => Get(nameof(NoSubtitlesTitle));
    public string NoSubtitlesDescription => Get(nameof(NoSubtitlesDescription));
    public string NoSuggestionsTitle => Get(nameof(NoSuggestionsTitle));
    public string NoSuggestionsDescription => Get(nameof(NoSuggestionsDescription));
    public string NoSuggestionsSummaryFormat => Get(nameof(NoSuggestionsSummaryFormat));
    public string ResultsSummaryFormat => Get(nameof(ResultsSummaryFormat));
    public string ApplyCountFormat => Get(nameof(ApplyCountFormat));
    public string Cancel => Get(nameof(Cancel));
    public string DiscardChangesPrompt => Get(nameof(DiscardChangesPrompt));
    public string Close => Get(nameof(Close));
    public string ApplySelected => Get(nameof(ApplySelected));
    public string ApplyRowAutomationFormat => Get(nameof(ApplyRowAutomationFormat));
    public string EditRowAutomationFormat => Get(nameof(EditRowAutomationFormat));
    public string CommitRowAutomationFormat => Get(nameof(CommitRowAutomationFormat));
    public string SpellingKind => Get(nameof(SpellingKind));
    public string SpacingKind => Get(nameof(SpacingKind));
    public string BothKinds => Get(nameof(BothKinds));
    public string ErrorTitle => Get(nameof(ErrorTitle));
    public string RequiresSubtitleParagraphs => Get(nameof(RequiresSubtitleParagraphs));
    public string MissingLibraryFormat => Get(nameof(MissingLibraryFormat));
    public string UnsupportedPlatform => Get(nameof(UnsupportedPlatform));
    public string LibraryVersionMismatchFormat => Get(nameof(LibraryVersionMismatchFormat));
    public string MissingModelFormat => Get(nameof(MissingModelFormat));
    public string ModelHashMismatchFormat => Get(nameof(ModelHashMismatchFormat));
    public string NativeErrorFormat => Get(nameof(NativeErrorFormat));
    public string UnknownNativeError => Get(nameof(UnknownNativeError));
    public string InvalidSuggestionRange => Get(nameof(InvalidSuggestionRange));
    public string AppliedFormat => Get(nameof(AppliedFormat));

    internal string ReasonHeading => Get(nameof(ReasonHeading));
    internal string OriginalSuggestionsNote => Get(nameof(OriginalSuggestionsNote));
    internal string DictionaryReason => Get(nameof(DictionaryReason));
    internal string DictionaryKind => Get(nameof(DictionaryKind));
    internal string OtherKind => Get(nameof(OtherKind));

    /// <summary>Gets the text for a Subtitle Edit UI language name such as <c>Korean</c>.</summary>
    internal static UiStrings For(string? uiLanguage)
    {
        var language = LanguageName(uiLanguage);
        return Cache.GetOrAdd(language, name => new UiStrings(PluginText.Load(typeof(UiStrings).Assembly, name)));
    }

    // Subtitle Edit sends language names; also accept culture names for Korean.
    private static string LanguageName(string? uiLanguage)
    {
        var language = (uiLanguage ?? string.Empty).Trim().Replace('_', '-');
        if (language.StartsWith("Korean", StringComparison.OrdinalIgnoreCase) ||
            language.Equals("ko", StringComparison.OrdinalIgnoreCase) ||
            language.StartsWith("ko-", StringComparison.OrdinalIgnoreCase) ||
            language.StartsWith("한국어", StringComparison.Ordinal))
        {
            return "Korean";
        }

        return language.Length == 0 ? "English" : language;
    }

    internal string Format(string format, params object[] arguments) =>
        string.Format(CultureInfo.CurrentCulture, format, arguments);

    internal string Reason(SuggestionReason reason) => reason switch
    {
        SuggestionReason.Typo => Get("ReasonTypo"),
        SuggestionReason.Particle => Get("ReasonParticle"),
        SuggestionReason.SingleMorpheme => Get("ReasonSingleMorpheme"),
        SuggestionReason.DeterminerNoun => Get("ReasonDeterminerNoun"),
        SuggestionReason.NounDeterminer => Get("ReasonNounDeterminer"),
        SuggestionReason.EndingNoun => Get("ReasonEndingNoun"),
        SuggestionReason.Adverb => Get("ReasonAdverb"),
        SuggestionReason.Auxiliary => Get("ReasonAuxiliary"),
        SuggestionReason.DependentNoun => Get("ReasonDependentNoun"),
        _ => Get("ReasonSpacing"),
    };

    internal string RulesInUse(int count) => count == 1 ? Get("RulesInUseOne") : Format(RulesInUseFormat, count);

    internal string Get(string key) => _text.Lookup(key);
}
