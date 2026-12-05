using SubtitleEdit.Plugins.Shared;
namespace SubtitleEdit.Plugins.AssaTagCheck;

/// <summary>How a rule is shown: name, explanation, icon and an example line.</summary>
public sealed record RuleInfo(RuleId Rule, string Name, string Description, string Icon, string Example, string Style = "Default", double DurationMs = 2000)
{
    public static IReadOnlyList<RuleInfo> All { get; } = new RuleInfo[]
    {
        new(RuleId.UnclosedBlock, PluginText.Get("UnclosedBlock", "Unclosed { block"),
            PluginText.Get("AnOverrideBlockWithoutItsClosingBrace", "An override block without its closing brace. Players hide the rest of the line or show the tags as text. The } is added where the tags end."),
            "mdi-code-braces", "{\\an8Look up!"),
        new(RuleId.StrayBrace, PluginText.Get("StrayBrace", "Stray } brace"),
            PluginText.Get("AWithoutItsADoubledOrTags", "A } without its {: a doubled }} or tags typed without the opening brace."),
            "mdi-code-braces-box", "\\an8}Look up!"),
        new(RuleId.MissingBackslash, PluginText.Get("MissingBackslash", "Missing backslash"),
            PluginText.Get("An8OrAn8IsACommentNot", "{an8} or {/an8} is a comment, not a tag, so it does nothing. The backslash is added."),
            "mdi-slash-forward", "{an8}Look up!"),
        new(RuleId.MissingParenthesis, PluginText.Get("MissingParenthesis", "Missing parenthesis"),
            PluginText.Get("PosMoveFadClipAndTNeed", "\\pos, \\move, \\fad, \\clip and \\t need their values in ( ). The missing parenthesis is added."),
            "mdi-code-parentheses", "{\\pos(960,80}Look up!"),
        new(RuleId.ArgumentSeparator, PluginText.Get("WrongSeparators", "Wrong separators"),
            PluginText.Get("ValuesInMustBeSeparatedByCommas", "Values in ( ) must be separated by commas, not spaces or semicolons."),
            "mdi-comma-circle-outline", "{\\pos(960 80)}Look up!"),
        new(RuleId.ArgumentCount, PluginText.Get("WrongNumberOfValues", "Wrong number of values"),
            PluginText.Get("PosTakesValuesMoveOrFadFade", "\\pos takes 2 values, \\move 4 or 6, \\fad 2, \\fade 7, \\clip 4. Players ignore the tag otherwise."),
            "mdi-counter", "{\\move(0,0,960)}Fly in"),
        new(RuleId.HtmlColor, PluginText.Get("HTMLColor", "HTML color"),
            PluginText.Get("ASSAColorsAreHBBGGRRBlueGreenRed", "ASSA colors are &HBBGGRR& - blue, green, red. A #RRGGBB color draws black. Converted to the ASSA form."),
            "mdi-palette-outline", "{\\c#FF6633}Orange"),
        new(RuleId.UnknownTag, PluginText.Get("UnknownTag", "Unknown tag"),
            PluginText.Get("ATagPlayersDonTKnowTag", "A tag players don't know. Tag names are case-sensitive: \\I1 is lower-cased to \\i1, others are removed."),
            "mdi-tag-hidden", "{\\I1}Italic? {\\glow3}No."),
        new(RuleId.InvalidValue, PluginText.Get("InvalidValue", "Invalid value"),
            PluginText.Get("ATagValuePlayersCanTRead", "A tag value players can't read, like \\fsbig or \\an0. Shown only - fix it by hand."),
            "mdi-alert-octagon-outline", "{\\fsbig}Huge"),

        new(RuleId.UndefinedStyle, PluginText.Get("UndefinedStyle", "Undefined style"),
            PluginText.Get("TheLineOrARTagUses", "The line or a \\r tag uses a style that isn't in the script. Style names are case-sensitive; a near match is used, otherwise Default."),
            "mdi-format-paint", PluginText.Get("WhoSThere", "Who's there?"), Style: "Sign"),
        new(RuleId.FirstWins, PluginText.Get("DuplicatePosition", "Duplicate position"),
            PluginText.Get("OnlyTheFirstPosMoveAnOrg", "Only the first \\pos/\\move, \\an, \\org and \\fad of a line is used. The others are removed."),
            "mdi-numeric-1-box-multiple-outline", "{\\an8}Top {\\an2}bottom?"),
        new(RuleId.FadeTooLong, PluginText.Get("FadeLongerThanLine", "Fade longer than line"),
            PluginText.Get("FadInOutIsLongerThanThe", "\\fad in + out is longer than the line is shown. The fade is shortened, keeping its proportions."),
            "mdi-transition", "{\\fad(800,800)}Quick line", DurationMs: 1000),
        new(RuleId.PositionOffScreen, PluginText.Get("PositionOffScreen", "Position off screen"),
            PluginText.Get("PosIsOutsideTheScriptResolutionPlayResX", "\\pos is outside the script resolution (PlayResX x PlayResY) - often a sign of a wrong resample. Shown only."),
            "mdi-image-filter-center-focus-weak", "{\\pos(2400,1300)}Where?"),

        new(RuleId.UnneededEndStart, PluginText.Get("UnneededEndStartTags", "Unneeded end/start tags"),
            PluginText.Get("ItalicBoldUnderlineOrStrikeoutEndedAnd", "Italic, bold, underline or strikeout ended and started again right away, started twice, or ended when not on. Removing them changes nothing on screen."),
            "mdi-tag-off-outline", "<i>One</i> <i>line</i>{\\b0}"),
        new(RuleId.Overridden, PluginText.Get("ChangedBeforeUse", "Changed before use"),
            PluginText.Get("ATagSetAgainBeforeAnyText", "A tag set again before any text is drawn - the first value is never seen."),
            "mdi-layers-remove", "{\\fs40\\fs60}Big"),
        new(RuleId.AlreadyInEffect, PluginText.Get("AlreadyInEffect", "Already in effect"),
            PluginText.Get("ATagThatSetsWhatIsAlready", "A tag that sets what is already set, by the style or earlier in the line."),
            "mdi-equal-box", "{\\c&H0000FF&}Red, {\\c&H0000FF&}red"),
        new(RuleId.EmptyBlock, PluginText.Get("EmptyBlock", "Empty block"),
            PluginText.Get("AnEmptyDoesNothing", "An empty {} does nothing."),
            "mdi-checkbox-blank-off-outline", "{}Hello"),
        new(RuleId.MergeBlocks, PluginText.Get("MergeAdjacentBlocks", "Merge adjacent blocks"),
            PluginText.Get("An8PosIsTheSameAsAn8", "{\\an8}{\\pos(960,80)} is the same as {\\an8\\pos(960,80)} - one block is easier to read."),
            "mdi-merge", "{\\an8}{\\fs60}Title"),
    };

    public static RuleInfo For(RuleId rule) => All.First(r => r.Rule == rule);
}
