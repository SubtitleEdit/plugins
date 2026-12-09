using System.Globalization;
using System.Text.Json;

namespace SubtitleEdit.Plugins.KoreanSpellCheck;

internal static class SuggestionCsv
{
    private static readonly string[] Headers =
    [
        "cue_number",
        "visible_in_current_table",
        "selected_for_apply",
        "manually_edited",
        "kind",
        "original_subtitle",
        "suggested_subtitle",
        "original_fragment",
        "replacement",
        "rule_id",
        "reason",
        "reason_description",
        "context",
        "source_start",
        "source_length",
        "ambiguous",
        "excluded_by_ambiguity_setting",
        "kiwi_version",
        "kiwi_best_model_score",
        "kiwi_alternative_model_scores",
        "kiwi_alternative_analyses",
        "kiwi_tokens",
    ];

    private sealed record TokenData(int Start, int Length, string Form, string Tag, float TypoCost);
    private sealed record AlternativeData(float Score, IReadOnlyList<TokenData> Tokens);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    internal static void Write(TextWriter writer, IReadOnlyList<SuggestionRow> allRows,
        IReadOnlyList<SuggestionRow> activeRows, bool excludeAmbiguous, string filter, UiStrings strings)
    {
        writer.WriteLine(string.Join(',', Headers.Select(header => Cell(header))));
        var activeBySuggestion = new Dictionary<Suggestion, SuggestionRow>(ReferenceEqualityComparer.Instance);
        foreach (var row in activeRows)
        {
            foreach (var suggestion in row.Suggestions)
            {
                activeBySuggestion[suggestion] = row;
            }
        }

        foreach (var row in allRows.OrderBy(item => item.ParagraphIndex))
        {
            foreach (var suggestion in row.Suggestions.OrderBy(item => item.Source.Range.Start))
            {
                activeBySuggestion.TryGetValue(suggestion, out var activeRow);
                var excluded = suggestion.Ambiguous && excludeAmbiguous;
                var candidate = suggestion.Candidate;
                var kiwi = suggestion.Kiwi;
                var suggestedText = activeRow?.EditedText ?? activeRow?.SuggestedText ?? row.SuggestedText;
                var values = new[]
                {
                    Cell(row.Cue),
                    Cell(Bool(activeRow is not null && activeRow.MatchesFilter(filter))),
                    Cell(Bool(!excluded && activeRow?.Checked == true)),
                    Cell(Bool(activeRow?.EditedText is not null)),
                    Cell(candidate.Kind.ToString()),
                    Cell(row.OriginalText, protectFormula: true),
                    Cell(suggestedText, protectFormula: true),
                    Cell(suggestion.Original, protectFormula: true),
                    Cell(candidate.Replacement, protectFormula: true),
                    Cell(candidate.RuleId),
                    Cell(candidate.Reason.ToString()),
                    Cell(candidate.Reason == SuggestionReason.Dictionary
                        ? (string.IsNullOrWhiteSpace(candidate.CustomReason) ? strings.DictionaryReason : candidate.CustomReason)
                        : strings.Reason(candidate.Reason), protectFormula: true),
                    Cell(candidate.Context, protectFormula: true),
                    Cell(suggestion.Source.Range.Start.ToString(CultureInfo.InvariantCulture)),
                    Cell(suggestion.Source.Range.Length.ToString(CultureInfo.InvariantCulture)),
                    Cell(Bool(suggestion.Ambiguous)),
                    Cell(Bool(excluded)),
                    Cell(kiwi is null ? string.Empty : Kiwi.Version),
                    Cell(kiwi?.BestScore.ToString("R", CultureInfo.InvariantCulture)),
                    Cell(kiwi is null ? string.Empty : JsonSerializer.Serialize(
                        kiwi.Alternatives.Select(alternative => alternative.Score))),
                    Cell(kiwi is null ? string.Empty : JsonSerializer.Serialize(
                        kiwi.Alternatives.Select(alternative => new AlternativeData(
                            alternative.Score, alternative.Tokens.Select(ToTokenData).ToArray())),
                        JsonOptions)),
                    Cell(kiwi is null ? string.Empty : JsonSerializer.Serialize(
                        kiwi.Tokens.Select(ToTokenData),
                        JsonOptions)),
                };
                writer.WriteLine(string.Join(',', values));
            }
        }
    }

    private static string Bool(bool value) => value ? "true" : "false";

    private static TokenData ToTokenData(Morpheme token) =>
        new(token.Start, token.Length, token.Form, token.Tag, token.TypoCost);

    private static string Cell(string? value, bool protectFormula = false)
    {
        value ??= string.Empty;
        if (protectFormula)
        {
            var firstNonWhitespace = value.FirstOrDefault(character => !char.IsWhiteSpace(character));
            if (firstNonWhitespace is '=' or '+' or '-' or '@')
            {
                value = "'" + value;
            }
        }

        return $"\"{value.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";
    }
}
