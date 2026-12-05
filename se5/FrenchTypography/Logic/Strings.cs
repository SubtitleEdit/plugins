using SubtitleEdit.Plugins.Shared;

namespace SubtitleEdit.Plugins.FrenchTypography.Logic;

/// <summary>
/// Typed access to the French Typography localization resources.
/// </summary>
public sealed class Strings
{
    private readonly PluginText _text;

    private Strings(PluginText text) => _text = text;

    public static Strings For(string? uiLanguage) =>
        new(PluginText.Load(typeof(Strings).Assembly, IsFrench(uiLanguage) ? "French" : uiLanguage));

    public static bool IsFrench(string? uiLanguage)
    {
        var language = (uiLanguage ?? string.Empty).Trim().ToLowerInvariant();
        return language == "fr" || language.StartsWith("fr-", StringComparison.Ordinal) || language.StartsWith("fr_", StringComparison.Ordinal)
            || language.StartsWith("french", StringComparison.Ordinal) || language.StartsWith("fran", StringComparison.Ordinal);
    }

    public string Title => _text.Lookup(nameof(Title));
    public string SettingsForBatch => _text.Lookup(nameof(SettingsForBatch));
    public string Untitled => _text.Lookup(nameof(Untitled));
    public string LinesFormat => _text.Lookup(nameof(LinesFormat));
    public string SelectedLine => _text.Lookup(nameof(SelectedLine));
    public string SelectedLinesFormat => _text.Lookup(nameof(SelectedLinesFormat));
    public string AllLines => _text.Lookup(nameof(AllLines));
    public string ScopeTip => _text.Lookup(nameof(ScopeTip));
    public string LinesToChangeFormat => _text.Lookup(nameof(LinesToChangeFormat));
    public string NothingToChange => _text.Lookup(nameof(NothingToChange));
    public string CleanText => _text.Lookup(nameof(CleanText));
    public string UsedForBatch => _text.Lookup(nameof(UsedForBatch));
    public string LinesCheckedFormat => _text.Lookup(nameof(LinesCheckedFormat));
    public string SelectedOfFormat => _text.Lookup(nameof(SelectedOfFormat));
    public string NothingToChangeMessage => _text.Lookup(nameof(NothingToChangeMessage));
    public string LineChangedMessage => _text.Lookup(nameof(LineChangedMessage));
    public string LinesChangedMessageFormat => _text.Lookup(nameof(LinesChangedMessageFormat));
    public string Failed => _text.Lookup(nameof(Failed));
    public string Cancel => _text.Lookup(nameof(Cancel));
    public string Ok => _text.Lookup(nameof(Ok));
    public string SelectAll => _text.Lookup(nameof(SelectAll));
    public string SelectAllTip => _text.Lookup(nameof(SelectAllTip));
    public string SelectNone => _text.Lookup(nameof(SelectNone));
    public string SelectNoneTip => _text.Lookup(nameof(SelectNoneTip));
    public string Invert => _text.Lookup(nameof(Invert));
    public string InvertTip => _text.Lookup(nameof(InvertTip));
    public string ChangeLineTip => _text.Lookup(nameof(ChangeLineTip));
    public string AboutHeading => _text.Lookup(nameof(AboutHeading));
    public string AboutText => _text.Lookup(nameof(AboutText));
    public string Legend => _text.Lookup(nameof(Legend));
    public string Variant => _text.Lookup(nameof(Variant));
    public string France => _text.Lookup(nameof(France));
    public string FranceTip => _text.Lookup(nameof(FranceTip));
    public string Canada => _text.Lookup(nameof(Canada));
    public string CanadaTip => _text.Lookup(nameof(CanadaTip));
    public string Space => _text.Lookup(nameof(Space));
    public string NoBreakSpace => _text.Lookup(nameof(NoBreakSpace));
    public string NoBreakSpaceTip => _text.Lookup(nameof(NoBreakSpaceTip));
    public string NarrowSpace => _text.Lookup(nameof(NarrowSpace));
    public string NarrowSpaceTip => _text.Lookup(nameof(NarrowSpaceTip));
    public string Quotes => _text.Lookup(nameof(Quotes));
    public string QuotesTip => _text.Lookup(nameof(QuotesTip));
    public string Ellipsis => _text.Lookup(nameof(Ellipsis));
    public string EllipsisTip => _text.Lookup(nameof(EllipsisTip));
    public string ConfigureHeading => _text.Lookup(nameof(ConfigureHeading));
    public string ConfigureText => _text.Lookup(nameof(ConfigureText));
}
