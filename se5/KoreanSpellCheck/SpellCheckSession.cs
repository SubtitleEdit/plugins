using SubtitleEdit.Plugins.Shared;

namespace SubtitleEdit.Plugins.KoreanSpellCheck;

internal sealed record Suggestion(Candidate Candidate, SourceRange Source, string Original,
    bool Ambiguous = false, string? ExclusionTarget = null, KiwiAnalysis? Kiwi = null);

internal sealed record KiwiAnalysis(float BestScore, IReadOnlyList<AnalysisResult> Alternatives,
    IReadOnlyList<Morpheme> Tokens);

internal sealed class SpellCheckSession
{
    private readonly PluginRequest _request;
    private readonly List<PluginParagraph> _paragraphs;
    private readonly int[] _selection;
    private readonly UiStrings _strings;
    private IReadOnlyList<AnalyzedText>? _analysis;

    private sealed record AnalyzedText(AnalysisText Source, IReadOnlyList<Morpheme> Tokens,
        IReadOnlyList<Candidate> Candidates, HashSet<int> AmbiguousBoundaries, KiwiAnalysis Kiwi);

    internal SpellCheckSession(PluginRequest request) : this(request, UiStrings.For(request.UiLanguage))
    {
    }

    internal SpellCheckSession(PluginRequest request, UiStrings strings)
    {
        _request = request;
        _strings = strings;
        _paragraphs = request.Subtitle.Paragraphs
            ?? throw new InvalidOperationException(_strings.RequiresSubtitleParagraphs);
        // SE clears selectedIndices when the user chooses All lines.
        _selection = request.SelectedIndices.Count == 0
            ? Enumerable.Range(0, _paragraphs.Count).ToArray()
            : request.SelectedIndices.Where(index => index >= 0 && index < _paragraphs.Count)
                .Distinct().Order().ToArray();
    }

    internal int SelectedCount => _selection.Length;
    internal bool HasAnalysis => _analysis is not null;

    internal bool HasNonKoreanTextOnly()
    {
        var hasLetters = false;
        foreach (var index in _selection)
        {
            var paragraph = _paragraphs[index];
            if (paragraph.IsComment)
            {
                continue;
            }

            foreach (var analysis in AnalysisText.FromCue(index, paragraph.Text))
            {
                foreach (var character in analysis.Text)
                {
                    if (KiwiCandidates.IsHangul(character))
                    {
                        return false;
                    }

                    hasLetters |= char.IsLetter(character);
                }
            }
        }

        return hasLetters;
    }

    internal List<Suggestion> Check(CancellationToken cancellationToken, bool excludeAmbiguous = true, IReadOnlyList<DictionaryEntry>? dictionary = null)
    {
        var suggestions = new List<Suggestion>();
        if (_selection.Length == 0)
        {
            return suggestions;
        }

        cancellationToken.ThrowIfCancellationRequested();
        var analysis = _analysis ??= Analyze(cancellationToken);
        foreach (var item in analysis)
        {
            cancellationToken.ThrowIfCancellationRequested();
            AddSuggestions(item, suggestions, excludeAmbiguous, dictionary);
        }

        return suggestions;
    }

    private List<AnalyzedText> Analyze(CancellationToken cancellationToken)
    {
        using var kiwi = new Kiwi(_strings);
        var selected = _selection.ToHashSet();
        var protectedNames = new HashSet<string>(StringComparer.Ordinal);
        var analyses = new List<(AnalysisText Text, List<Morpheme> BasicTokens)>();
        for (var index = 0; index < _paragraphs.Count; index++)
        {
            var paragraph = _paragraphs[index];
            if (paragraph.IsComment)
            {
                continue;
            }

            foreach (var analysis in AnalysisText.FromCue(index, paragraph.Text))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (analysis.Text.Any(KiwiCandidates.IsHangul))
                {
                    var basic = kiwi.Analyze(analysis.Text, fuzzy: false);
                    foreach (var token in basic)
                    {
                        if (token.Tag == "NNP" && token.TypoCost == 0 && token.Length > 0 &&
                            token.Start >= 0 && token.End <= analysis.Text.Length &&
                            token.Form.All(KiwiCandidates.IsHangul) &&
                            analysis.Text.AsSpan(token.Start, token.Length).SequenceEqual(token.Form))
                        {
                            protectedNames.Add(token.Form);
                        }
                    }

                    if (selected.Contains(index))
                        analyses.Add((analysis, basic));
                }
            }
        }

        var result = new List<AnalyzedText>(analyses.Count);
        foreach (var (analysis, basic) in analyses)
        {
            cancellationToken.ThrowIfCancellationRequested();
            result.Add(AnalyzeText(kiwi, analysis, basic, protectedNames));
        }

        return result;
    }

    private static AnalyzedText AnalyzeText(Kiwi kiwi, AnalysisText analysis, IReadOnlyList<Morpheme> basic,
        HashSet<string> protectedNames)
    {
        var text = analysis.Text;
        var bestAnalysis = kiwi.AnalyzeAlternatives(text, 1)[0];
        var tokens = bestAnalysis.Tokens;
        var kiwiAnalysis = new KiwiAnalysis(bestAnalysis.Score, [bestAnalysis], tokens);
        var basicTypos = KiwiCandidates.Typos(text, basic).ToHashSet();
        var candidates = KiwiCandidates.Typos(text, tokens)
            .Where(candidate => basicTypos.Contains(candidate) ||
                !protectedNames.Contains(text.Substring(candidate.Range.Start, candidate.Range.Length)))
            .Select(candidate => candidate with
            {
                AmbiguousSpelling = IsAmbiguousSpelling(text, tokens, candidate, basicTypos, protectedNames),
            })
            .Concat(KiwiCandidates.Spacing(text, kiwi.Space(text))
                .Union(KiwiCandidates.RequiredAuxiliarySpacing(tokens))
                .Union(KiwiCandidates.RequiredDependentNounSpacing(tokens))
                .Union(KiwiCandidates.RequiredWordBoundarySpacing(tokens))
                .Union(KiwiCandidates.RequiredParticleSpacing(text, tokens)));

        var filtered = KiwiCandidates.Filter(text, tokens, candidates).ToList();
        var determinerBoundaries = filtered.Where(candidate => candidate.Reason == SuggestionReason.DeterminerNoun &&
            tokens.Any(token => token.Start == candidate.Range.Start && token.Tag == "NNB"))
            .Select(candidate => candidate.Range.Start).ToHashSet();
        var predicateBoundaries = filtered.Where(candidate => candidate.Kind == IssueKind.Spacing &&
            candidate.Range.Length == 0 &&
            tokens.Any(token => token.End == candidate.Range.Start && token.Tag is "EC" or "EF") &&
            tokens.Any(token => token.Start == candidate.Range.Start &&
                (token.Tag.StartsWith("VV", StringComparison.Ordinal) || token.Tag.StartsWith("VA", StringComparison.Ordinal))))
            .Select(candidate => candidate.Range.Start).ToHashSet();
        // Even a zero-cost adverb analysis can mistake a compound for
        // separate words. Reuse the top-N intact-word ambiguity guard.
        var adverbBoundaries = filtered.Where(candidate => candidate.Kind == IssueKind.Spacing &&
            candidate.Range.Length == 0 && KiwiCandidates.IsRequiredAdverbBoundary(tokens, candidate.Range.Start))
            .Select(candidate => candidate.Range.Start).ToHashSet();
        // An ending or an intact word may span a proposed boundary.
        var ambiguousBoundaries = filtered.Where(candidate => candidate.Kind == IssueKind.Spacing &&
            candidate.Range.Length == 0 &&
            tokens.Any(token => token.End == candidate.Range.Start && token.Tag == "ETM") &&
            tokens.Any(token => token.Start == candidate.Range.Start && token.Tag == "NNB"))
            .Select(candidate => candidate.Range.Start).ToHashSet();
        ambiguousBoundaries.UnionWith(determinerBoundaries);
        ambiguousBoundaries.UnionWith(predicateBoundaries);
        ambiguousBoundaries.UnionWith(adverbBoundaries);
        if (ambiguousBoundaries.Count > 0)
        {
            var alternatives = kiwi.AnalyzeAlternatives(text, 10);
            kiwiAnalysis = kiwiAnalysis with
            {
                Alternatives = alternatives,
            };
            // A top-N search can rank an intact morpheme above the split found
            // by the single-best search. Preserve it if it needs no typo edit.
            var intactBoundaries = ambiguousBoundaries.Where(boundary =>
                alternatives.TakeWhile(alternative => alternative.Score >= alternatives[0].Score)
                    .Any(alternative => HasIntactMorpheme(alternative, boundary))).ToHashSet();
            filtered.RemoveAll(candidate => candidate.Kind == IssueKind.Spacing &&
                candidate.Range.Length == 0 && intactBoundaries.Contains(candidate.Range.Start));
            ambiguousBoundaries.ExceptWith(intactBoundaries);

            ambiguousBoundaries.RemoveWhere(boundary =>
            {
                var determiner = determinerBoundaries.Contains(boundary);
                if ((determiner || predicateBoundaries.Contains(boundary) || adverbBoundaries.Contains(boundary)) &&
                    alternatives.Skip(1).Any(alternative => alternatives[0].Score - alternative.Score <= 3.0f &&
                        HasIntactMorpheme(alternative, boundary)))
                    return false;
                if (determiner)
                {
                    var noun = tokens.First(t => t.Start == boundary && t.Tag == "NNB");
                    var modifier = tokens.Last(t => t.End == boundary && t.Tag == "MM");
                    // A case-marked nominal can be one dictionary word even
                    // when the surrounding sentence favors a determiner split.
                    var caseMarked = tokens.Any(t => t.Start == noun.End && t.Tag.StartsWith("JK", StringComparison.Ordinal));
                    return !(caseMarked && kiwi.IsDictionaryNoun(text[modifier.Start..noun.End]));
                }
                if (KiwiCandidates.IsRequiredGeoCopulaBoundary(text, tokens, boundary))
                    return true;

                var right = tokens.FirstOrDefault(token => token.Start == boundary && token.Tag == "NNB");
                // A subtitle ending at punctuation often lacks the rest of a
                // spoken sentence; retain less dominant ending analyses there.
                var trailing = right is not null ? text[right.End..].TrimStart() : string.Empty;
                var maxScoreGap = right is not null && (trailing.Length == 0 || char.IsPunctuation(trailing[0]))
                    ? 6.0f : 3.0f;
                return !KiwiCandidates.HasPlausibleEndingAcrossBoundary(alternatives, boundary, maxScoreGap);
            });
        }

        filtered.RemoveAll(candidate =>
        {
            var boundary = candidate.Range.Start;
            if (candidate.Kind != IssueKind.Spacing || candidate.Range.Length != 0 ||
                !KiwiCandidates.ShouldKeepReportedEnding(text, tokens, boundary))
                return false;

            if (ambiguousBoundaries.Contains(boundary)) return true;

            // The next physical line can bias the whole cue toward a dependent noun.
            // Keep the original when analysis of the line alone finds a joined ending.
            if (analysis.LineBeforeBreak(boundary + 1) is not { } line) return false;
            var relativeBoundary = boundary - line.Start;
            return kiwi.Analyze(text.Substring(line.Start, line.Length)).Any(token =>
                token.Start < relativeBoundary && token.End > relativeBoundary && token.Tag is "EC" or "EF");
        });

        // Local subtitle/lexical ambiguity can survive even when every top-N
        // analysis agrees on the split. Do not trust the whole-cue score alone.
        ambiguousBoundaries.UnionWith(filtered.Where(candidate =>
            KiwiCandidates.IsRiskyJoinedBoundary(analysis, tokens, candidate))
            .Select(candidate => candidate.Range.Start));

        // Names recognized in another cue are evidence for keeping the spelling,
        // but the same surface form can also be an ordinary phrase here.
        ambiguousBoundaries.UnionWith(filtered.Where(candidate =>
            candidate.Kind == IssueKind.Spacing && candidate.Range.Length == 0 &&
            candidate.Replacement == " " &&
            IsInsideKnownName(text, tokens, candidate.Range.Start, protectedNames))
            .Select(candidate => candidate.Range.Start));

        // Keep the candidates before dictionary conflicts are resolved so a later toggle can restore them.
        return new(analysis, tokens, filtered, ambiguousBoundaries, kiwiAnalysis);
    }

    private static bool IsAmbiguousSpelling(string text, IReadOnlyList<Morpheme> tokens, Candidate candidate,
        HashSet<Candidate> basicTypos, HashSet<string> protectedNames)
    {
        var range = candidate.Range;
        var changed = tokens.FirstOrDefault(t => t.Start == range.Start && t.Length == range.Length && t.TypoCost > 0);
        if (changed is null) return false;

        // Even the basic transformer can substitute an unrelated proper name.
        var original = text.Substring(range.Start, range.Length);
        if (changed.Tag == "NNP")
            return protectedNames.Contains(original) || !protectedNames.Contains(candidate.Replacement);

        // Repeated exclamations provide no independent context for choosing
        // a different word. Keep explicit basic-rule corrections available.
        return changed.Tag is "NNG" or "IC" or "MAG" && !basicTypos.Contains(candidate) &&
            !tokens.Any(t => t.Length > 0 && t.TypoCost == 0 && t.Form.Any(char.IsLetterOrDigit) &&
                !text.AsSpan(t.Start, t.Length).SequenceEqual(original));
    }

    private static bool HasIntactMorpheme(AnalysisResult alternative, int boundary) =>
        alternative.Tokens.Any(token => token.Start < boundary && boundary < token.End &&
            token.TypoCost == 0 && token.Tag is not ("EC" or "EF"));

    private static void AddSuggestions(AnalyzedText analysis, List<Suggestion> suggestions,
        bool excludeAmbiguous, IReadOnlyList<DictionaryEntry>? dictionary)
    {
        var text = analysis.Source.Text;
        var candidates = dictionary is { Count: > 0 }
            ? CorrectionDictionary.Apply(text, analysis.Tokens, analysis.Candidates, dictionary)
            : analysis.Candidates;
        var accepted = new List<Suggestion>();
        foreach (var candidate in candidates)
        {
            var ambiguous = candidate.AmbiguousSpelling || candidate.Kind == IssueKind.Spacing && candidate.Range.Length == 0 &&
                analysis.AmbiguousBoundaries.Contains(candidate.Range.Start);
            if (ambiguous && excludeAmbiguous) continue;
            if (analysis.Source.ToSource(candidate.Range) is not { } source ||
                accepted.Any(previous => previous.Source.Range.ConflictsWith(source.Range)))
            {
                continue;
            }

            accepted.Add(new Suggestion(candidate, source, text.Substring(candidate.Range.Start, candidate.Range.Length),
                ambiguous, GetExclusionTarget(text, candidate.Range), analysis.Kiwi));
        }

        suggestions.AddRange(accepted.OrderBy(suggestion => suggestion.Source.Range.Start));
    }

    private static string? GetExclusionTarget(string text, TextRange range)
    {
        // A space insertion has no original text of its own. Use the expression
        // around the edit in normalized subtitle text, where markup is already removed.
        var word = ExpandToWordEdges(text, range);
        var target = text[word.Start..word.End].Trim();
        return target.Any(char.IsLetterOrDigit) ? target : null;
    }

    private static bool IsInsideKnownName(string text, IReadOnlyList<Morpheme> tokens, int boundary,
        IReadOnlySet<string> protectedNames)
    {
        if (protectedNames.Count == 0) return false;
        var word = ExpandToWordEdges(text, new TextRange(boundary, 0));
        if (boundary <= word.Start || boundary >= word.End) return false;
        if (protectedNames.Contains(text[word.Start..word.End])) return true;

        // A particle can be attached to the name, with a space missing after it.
        return tokens.Any(token => token.Start > boundary && token.Start < word.End &&
            (token.Tag.StartsWith('J') || token.Tag == "VCP") &&
            protectedNames.Contains(text[word.Start..token.Start]));
    }

    private static TextRange ExpandToWordEdges(string text, TextRange range)
    {
        var start = range.Start;
        var end = range.End;
        while (start > 0 && char.IsLetterOrDigit(text[start - 1])) start--;
        while (end < text.Length && char.IsLetterOrDigit(text[end])) end++;
        return new TextRange(start, end - start);
    }

    internal PluginResponse Apply(
        IEnumerable<Suggestion> selected,
        IReadOnlyDictionary<int, string>? editedParagraphs = null)
    {
        var edits = editedParagraphs?
            .Where(item => item.Key >= 0 && item.Key < _paragraphs.Count &&
                           Array.BinarySearch(_selection, item.Key) >= 0)
            .ToDictionary(item => item.Key, item => item.Value)
            ?? new Dictionary<int, string>();
        var groups = selected.Where(suggestion => Array.BinarySearch(_selection, suggestion.Source.ParagraphIndex) >= 0)
            .GroupBy(suggestion => suggestion.Source.ParagraphIndex);
        var output = _paragraphs.ToList();
        var changedParagraphs = 0;
        foreach (var group in groups)
        {
            if (edits.ContainsKey(group.Key))
            {
                continue;
            }

            var paragraph = _paragraphs[group.Key];
            var updated = paragraph.Text;
            var applied = new List<TextRange>();
            foreach (var suggestion in group.OrderByDescending(item => item.Source.Range.Start)
                         .ThenByDescending(item => item.Source.Range.Length))
            {
                var range = suggestion.Source.Range;
                if (range.Start < 0 || range.Length < 0 || range.End > paragraph.Text.Length ||
                    !paragraph.Text.AsSpan(range.Start, range.Length).SequenceEqual(suggestion.Original) ||
                    applied.Any(previous => previous.ConflictsWith(range)))
                {
                    continue;
                }

                updated = updated.Remove(range.Start, range.Length).Insert(range.Start, suggestion.Candidate.Replacement);
                applied.Add(range);
            }

            if (applied.Count > 0)
            {
                output[group.Key] = paragraph.Clone();
                output[group.Key].Text = updated;
                changedParagraphs++;
            }
        }

        foreach (var (index, text) in edits)
        {
            if (string.Equals(_paragraphs[index].Text, text, StringComparison.Ordinal))
            {
                continue;
            }

            output[index] = _paragraphs[index].Clone();
            output[index].Text = text;
            changedParagraphs++;
        }

        return changedParagraphs == 0 ? new PluginResponse() : new PluginResponse
        {
            Status = PluginStatus.Ok,
            Message = _strings.Format(_strings.AppliedFormat, changedParagraphs),
            UndoDescription = _strings.Title,
            Subtitle = new PluginSubtitle
            {
                Format = _request.Subtitle.Format,
                Paragraphs = output,
            },
        };
    }
}
