using System.Globalization;
using SubtitleEdit.Plugins.Shared;

namespace SubtitleEdit.Plugins.KoreanSpellCheck.Tests;

public sealed class SuggestionCsvTests
{
    [Fact]
    public void ExportsTableStateKiwiAnalysisAndAmbiguityDecision()
    {
        const string original = "=SUM(1,2), \"raw\"";
        var token = new Morpheme(0, 2, "text", "NNG", 1.5f);
        var kiwi = new KiwiAnalysis(0.25f,
            [new AnalysisResult(0.25f, [token]), new AnalysisResult(-0.5f, [])], [token]);
        var spelling = new Suggestion(
            new Candidate("kiwi.basic-typo", IssueKind.Spelling, new TextRange(0, 1), "x"),
            new SourceRange(0, new TextRange(0, 1)), "=", Kiwi: kiwi);
        var ambiguous = new Suggestion(
            new Candidate("kiwi.spacing", IssueKind.Spacing, new TextRange(1, 0), " "),
            new SourceRange(0, new TextRange(1, 0)), string.Empty, Ambiguous: true, Kiwi: kiwi);
        var allRow = new SuggestionRow(0, original, [spelling, ambiguous], "SubRip",
            UiStrings.For("en"), () => { });
        var activeRow = new SuggestionRow(0, original, [spelling], "SubRip",
            UiStrings.For("en"), () => { });
        activeRow.SetEditedText("manually edited");

        using var output = new StringWriter(CultureInfo.InvariantCulture);
        SuggestionCsv.Write(output, [allRow], [activeRow], excludeAmbiguous: true, "all", UiStrings.For("en"));
        var csv = output.ToString();

        Assert.Contains("\"cue_number\",\"visible_in_current_table\",\"selected_for_apply\"", csv);
        Assert.Contains("\"1\",\"true\",\"true\",\"true\",\"Spelling\"", csv);
        Assert.Contains("\"1\",\"false\",\"false\",\"false\",\"Spacing\"", csv);
        Assert.Contains("\"'=SUM(1,2), \"\"raw\"\"\"", csv);
        Assert.Contains("\"0.25.0\",\"0.25\",\"[0.25,-0.5]\"", csv);
        Assert.Contains("\"true\",\"true\",\"0.25.0\"", csv);
        Assert.Contains("\"\"score\"\":-0.5,\"\"tokens\"\":[]", csv);
        Assert.Contains("\"\"start\"\":0,\"\"length\"\":2,\"\"form\"\":\"\"text\"\",\"\"tag\"\":\"\"NNG\"\",\"\"typoCost\"\":1.5", csv);
        Assert.Contains("\"manually edited\"", csv);
    }
}
