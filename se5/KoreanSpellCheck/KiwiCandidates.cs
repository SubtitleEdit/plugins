using System.Text.RegularExpressions;

namespace SubtitleEdit.Plugins.KoreanSpellCheck;

internal enum IssueKind { Spelling, Spacing, Other }
internal enum SuggestionReason { Dictionary, Typo, Particle, SingleMorpheme, DeterminerNoun, NounDeterminer, EndingNoun, Adverb, Auxiliary, DependentNoun, WordBoundary }

internal sealed record Candidate(string RuleId, IssueKind Kind, TextRange Range, string Replacement,
    SuggestionReason Reason = SuggestionReason.Typo, string? Context = null, string? CustomReason = null,
    bool AmbiguousSpelling = false);

internal static partial class KiwiCandidates
{
    internal static bool IsHangul(char value) => value is >= '가' and <= '힣';

    // Scores are model scores, not probabilities. A small gap is a conservative
    // ambiguity signal, not proof that either grammatical analysis is correct.
    internal static bool HasPlausibleEndingAcrossBoundary(IReadOnlyList<AnalysisResult> analyses, int boundary,
        float maxScoreGap = 3.0f)
    {
        if (analyses.Count == 0) return false;
        var best = analyses[0].Score;
        return analyses.Skip(1).Any(analysis => best - analysis.Score <= maxScoreGap &&
            analysis.Tokens.Any(token => token.Start < boundary && token.End > boundary &&
                token.Tag is "EC" or "EF"));
    }

    internal static bool ShouldKeepReportedEnding(string text, IReadOnlyList<Morpheme> tokens, int boundary)
    {
        if (boundary < 2 || boundary >= text.Length || !text.AsSpan(boundary - 2, 3).SequenceEqual("다는데"))
            return false;

        var noun = tokens.FirstOrDefault(token => token.Start == boundary && token is { Form: "데", Tag: "NNB" });
        return noun is not null && !tokens.Any(token => token.Start == noun.End &&
            token.Tag is "JKS" or "JKO" or "JKB" or "JKG" or "VCP");
    }

    internal static IEnumerable<Candidate> Typos(string text, IReadOnlyList<Morpheme> tokens)
    {
        foreach (var token in tokens)
        {
            // A decomposed ending or overlapping token is not a standalone surface edit.
            if (!(token.TypoCost > 0) || token.Length <= 0 || token.Start < 0 || token.End > text.Length ||
                token.Form.Length == 0 || !token.Form.All(IsHangul) ||
                tokens.Any(other => !ReferenceEquals(other, token) && other.Length > 0 &&
                    token.Start < other.End && other.Start < token.End))
            {
                continue;
            }

            var original = text.Substring(token.Start, token.Length);
            var replacement = PastEndingReplacement(text, tokens, token, original);
            if (replacement is not null && original != replacement && original.All(IsHangul) &&
                !IsInterruptedSyllable(text, token) &&
                !IsProtectedPronounTypo(token, original) &&
                // Don't let an uncertain particle correction change its grammatical role.
                (token.Tag != "JKG" || original is not ("이" or "가" or "을" or "를" or "은" or "는")))
            {
                yield return new("kiwi.basic-typo", IssueKind.Spelling, new TextRange(token.Start, token.Length),
                    replacement);
            }
        }

        // The contracted copula is 거예요, not 거에요. Require Kiwi's
        // dependent noun + copula analysis so locative 에요 is untouched.
        foreach (var token in tokens)
        {
            if (token is not { Form: "에요", Tag: "EC" or "EF", Length: 2, TypoCost: 0 } ||
                token.Start <= 0 || token.End > text.Length ||
                !text.AsSpan(token.Start - 1, 3).SequenceEqual("거에요") ||
                !tokens.Any(noun => noun.Start == token.Start - 1 &&
                    noun is { Form: "거", Tag: "NNB", Length: 1, TypoCost: 0 }) ||
                !tokens.Any(copula => copula.Start == token.Start &&
                    copula is { Form: "이", Tag: "VCP", Length: 0, TypoCost: 0 }))
                continue;

            yield return new("kiwi.basic-typo", IssueKind.Spelling, new TextRange(token.Start, 2), "예요");
        }
    }

    // A valid personal pronoun can be misread as another person by fuzzy
    // analysis (네가 -> 나/NP + 가/JKS). Do not change the speaker or addressee
    // based on a model spelling score; explicit dictionary rules still apply.
    private static bool IsProtectedPronounTypo(Morpheme token, string original) =>
        token.Tag == "NP" &&
        original is "나" or "너" or "저" or "내" or "네" or "제" or
            "우리" or "저희" or "너희" or "니" or "너네" or "얘" or "걔" or "쟤" or
            "내가" or "네가" or "제가";

    // A standalone past-tense ending must agree with a regular, unchanged
    // consonant-final stem. Kiwi's fuzzy search can otherwise change both the
    // vowel and the final consonant (찾앗 -> 찾었).
    private static string? PastEndingReplacement(string text, IReadOnlyList<Morpheme> tokens,
        Morpheme token, string original)
    {
        if (token.Tag != "EP" || token.Form is not ("았" or "었") ||
            original is not ("앗" or "엇" or "았" or "었"))
            return token.Form;

        var stem = tokens.LastOrDefault(item => item.End == token.Start && item.Length > 0 &&
            item.TypoCost == 0 && IsPredicate(item) && item.Start >= 0 &&
            text.AsSpan(item.Start, item.Length).SequenceEqual(item.Form));
        if (stem is not null && IsHangul(text[token.Start - 1]))
        {
            var syllable = text[token.Start - 1] - '가';
            var final = syllable % 28;
            var vowel = syllable / 28 % 21;
            // Skip vowel-final and potentially irregular stems. This is not
            // a general conjugator.
            if (final != 0 && final is not (7 or 17 or 19 or 27) &&
                !stem.Tag.EndsWith("-I", StringComparison.Ordinal))
                return vowel is 0 or 2 or 8 ? "았" : "었";
        }

        // Without a reliable stem, do not silently change the vowel.
        return original[0] is '앗' or '았'
            ? (token.Form == "았" ? token.Form : null)
            : (token.Form == "었" ? token.Form : null);
    }

    // A standalone syllable before an ellipsis may be the beginning of an
    // interrupted word, rather than a misspelling (e.g. "꿰...").
    private static bool IsInterruptedSyllable(string text, Morpheme token) =>
        token.Length == 1 && (token.Start == 0 || !char.IsLetterOrDigit(text[token.Start - 1])) &&
        (text.AsSpan(token.End).StartsWith("...", StringComparison.Ordinal) ||
         text.AsSpan(token.End).StartsWith("…", StringComparison.Ordinal));

    // Projection only: confidence filtering is independent of whitespace alignment.
    internal static IEnumerable<Candidate> Spacing(string text, string spaced)
    {
        // Align the original characters before turning whitespace changes into source edits.
        if (!text.Where(c => !char.IsWhiteSpace(c)).SequenceEqual(spaced.Where(c => !char.IsWhiteSpace(c))))
        {
            yield break;
        }

        var before = 0;
        var after = 0;
        while (before < text.Length && after < spaced.Length)
        {
            var gapStart = before;
            var spacedGapStart = after;
            while (before < text.Length && char.IsWhiteSpace(text[before])) before++;
            while (after < spaced.Length && char.IsWhiteSpace(spaced[after])) after++;
            var gapLength = before - gapStart;
            var spacedGapLength = after - spacedGapStart;
            if (gapLength != spacedGapLength && gapStart > 0 && before < text.Length && after < spaced.Length &&
                text.AsSpan(gapStart, gapLength).IndexOfAnyExcept(' ') < 0 &&
                spaced.AsSpan(spacedGapStart, spacedGapLength).IndexOfAnyExcept(' ') < 0)
            {
                yield return new("kiwi.spacing", IssueKind.Spacing, new TextRange(gapStart, gapLength),
                    spaced.Substring(spacedGapStart, spacedGapLength));
            }

            before++;
            after++;
        }
    }

    internal static IEnumerable<Candidate> RequiredAuxiliarySpacing(IReadOnlyList<Morpheme> tokens)
    {
        for (var index = 1; index < tokens.Count; index++)
        {
            var left = tokens[index - 1];
            var right = tokens[index];
            if (left.End == right.Start && (IsRequiredHaAuxiliary(left, right) ||
                IsRequiredDerivedAuxiliarySpacing(tokens, left, right)))
                yield return new("kiwi.spacing", IssueKind.Spacing, new TextRange(right.Start, 0), " ");
        }
    }

    // Obligation (-어야 하다) and habitual actions (-곤/-고는 하다).
    private static bool IsRequiredHaAuxiliary(Morpheme? left, Morpheme? right) =>
        left is { Tag: "EC", Form: "어야" or "아야" or "여야" or "곤" or "고는", TypoCost: 0 } &&
        right is { Tag: "VX", Form: "하", TypoCost: 0 };

    // A derived predicate conjugated to at least three surface syllables
    // must be separated from these auxiliaries (생각해 보다, 프린트되어 있다).
    // A small allowlist avoids such joined formations as 궁금해하다.
    private static bool IsRequiredDerivedAuxiliarySpacing(IReadOnlyList<Morpheme> tokens,
        Morpheme? left, Morpheme? right)
    {
        if (left is not { Tag: "EC", Form: "아" or "어" or "여", TypoCost: 0 } ||
            right is not { Form: "보" or "있" or "주" or "두" or "놓" or "버리", TypoCost: 0 } ||
            (right.Tag != "VX" && !IsPredicate(right)) || left.End != right.Start)
            return false;

        // The suffix and ending may occupy separate syllables (되어, 하여)
        // or overlap in a contraction (돼, 해).
        bool EndsBeforeAuxiliary(Morpheme stem) =>
            stem.Length > 0 && stem.TypoCost == 0 && stem.Start <= left.Start &&
            (stem.End == left.Start || stem.End == left.End);

        if (tokens.Any(suffix => suffix is { Tag: "XSV" or "XSA", Form: "하" or "되" } &&
            EndsBeforeAuxiliary(suffix) &&
            tokens.Any(root => root.End == suffix.Start && root.Tag is "NNG" or "XR" &&
                root.Length > 0 && root.TypoCost == 0 && left.End - root.Start >= 3)))
            return true;

        // Kiwi may analyze a lexicalized -하다/-되다 predicate as one token
        // instead of exposing its derivational suffix. Retain the same length
        // and ending constraints in that representation.
        return tokens.Any(stem => IsPredicate(stem) && stem.Form.Length > 1 &&
            stem.Form.All(IsHangul) && (stem.Form.EndsWith('하') || stem.Form.EndsWith('되')) &&
            EndsBeforeAuxiliary(stem) && left.End - stem.Start >= 3);
    }

    // Restrict generated dependent-noun gaps to unambiguous lexical pairs.
    // NN(B) tags alone do not prove a separate word boundary.
    private static bool IsRequiredDependentNounBoundary(Morpheme? left, Morpheme? right) =>
        left is { Tag: "NNB", TypoCost: 0 } && right is { TypoCost: 0 } &&
        ((left.Form == "줄" && right.Tag.StartsWith("VV", StringComparison.Ordinal) &&
            right.Form is "알" or "모르") ||
         (left.Form is "거" or "것" &&
            (right is { Tag: "MAG", Form: "좀" } ||
             (right.Tag.StartsWith("VA", StringComparison.Ordinal) && right.Form == "같"))));

    internal static IEnumerable<Candidate> RequiredDependentNounSpacing(IReadOnlyList<Morpheme> tokens)
    {
        for (var index = 1; index < tokens.Count; index++)
        {
            var left = tokens[index - 1];
            var right = tokens[index];
            if (left.Length > 0 && right.Length > 0 && left.End == right.Start &&
                IsRequiredDependentNounBoundary(left, right))
                yield return new("kiwi.spacing", IssueKind.Spacing, new TextRange(right.Start, 0), " ");
        }
    }

    // The complement particle is attached to the noun, not to the negative copula.
    // Keep this narrow rather than treating VCN as an ordinary predicate everywhere.
    private static bool IsRequiredNegativeCopulaBoundary(Morpheme? left, Morpheme? right) =>
        left is { Tag: "JKC", Form: "이" or "가", TypoCost: 0 } &&
        right is { Tag: "VCN", Form: "아니", TypoCost: 0 };

    // Generate only explicit, independent adverb boundaries. In particular,
    // NNG + 없이 is not a general rule: 끝없이, 틀림없이, etc. are words.
    private static bool IsRequiredAdverbBoundary(Morpheme? left, Morpheme? right)
    {
        if (left is not { TypoCost: 0, Length: > 0 } ||
            right is not { TypoCost: 0, Length: > 0 } || left.End != right.Start)
            return false;

        var independent = right is { Tag: "MAG", Form: "그저" or "정말" or "그냥" or "너무" };
        if (independent && left.Tag is "JX" or "JKS" or "JKO" or "JKB" or "JKC" or "JC")
            return true;

        if (left is { Tag: "MAG", Form: "그저" or "정말" or "그냥" or "너무" } &&
            right.Tag is "NNG" or "NP" && right.Form != "께")
            return true;

        if (left is { Tag: "NNG", Form: "별일" or "이유" or "문제" } &&
            right is { Tag: "MAG", Form: "없이" })
            return true;

        return left is { Tag: "MAG", Form: "그저" or "없이" } &&
            (right.Tag == "MAG" || (IsPredicate(right) &&
                !(left.Form == "없이" && right.Form == "하")));
    }

    internal static bool IsRequiredAdverbBoundary(IReadOnlyList<Morpheme> tokens, int boundary) =>
        IsRequiredAdverbBoundary(
            tokens.LastOrDefault(token => token.End == boundary && token.Length > 0),
            tokens.FirstOrDefault(token => token.Start == boundary && token.Length > 0));

    internal static IEnumerable<Candidate> RequiredWordBoundarySpacing(IReadOnlyList<Morpheme> tokens)
    {
        for (var index = 1; index < tokens.Count; index++)
        {
            var left = tokens[index - 1];
            var right = tokens[index];
            if (left.Length > 0 && right.Length > 0 && left.End == right.Start &&
                (IsRequiredNegativeCopulaBoundary(left, right) || IsRequiredAdverbBoundary(left, right)))
                yield return new("kiwi.spacing", IssueKind.Spacing, new TextRange(right.Start, 0), " ");
        }
    }

    private static bool IsNominalBunParticle(IReadOnlyList<Morpheme> tokens, Morpheme? left, Morpheme? right) =>
        left is { Tag: "NNG" or "NNP" or "NNB" or "NP" or "NR", TypoCost: 0 } &&
        right is { Tag: "NNB" or "JX", Form: "뿐", TypoCost: 0 } &&
        tokens.Any(token => token.Start == right.End && token is { Tag: "VCP", Form: "이", TypoCost: 0 });

    internal static IEnumerable<Candidate> RequiredParticleSpacing(string text, IReadOnlyList<Morpheme> tokens)
    {
        foreach (var right in tokens)
        {
            if (right is not { Tag: "NNB" or "JX", Form: "뿐" } ||
                right.Start <= 0 || right.End > text.Length)
                continue;

            var start = right.Start;
            while (start > 0 && text[start - 1] == ' ') start--;
            if (start == right.Start) continue;
            var left = tokens.LastOrDefault(token => token.End == start && token.Length > 0);
            if (IsNominalBunParticle(tokens, left, right))
                yield return new("kiwi.spacing", IssueKind.Spacing, new TextRange(start, right.Start - start), "");
        }
    }

    // Accept spacing candidates only at dependable boundaries.
    internal static IEnumerable<Candidate> Filter(string text, IReadOnlyList<Morpheme> tokens,
        IEnumerable<Candidate> candidates)
    {
        var quoted = WrittenQuotation().Matches(text).Select(match => match.Groups["literal"])
            .Select(group => new TextRange(group.Index, group.Length)).ToArray();
        foreach (var candidate in candidates)
        {
            var range = candidate.Range;
            if (quoted.Any(item => range.Start < item.End && item.Start < range.End))
            {
                continue;
            }

            if (candidate.Kind == IssueKind.Spacing &&
                !IsReliableSpacing(text, tokens, candidate))
            {
                continue;
            }

            if (candidate.Kind == IssueKind.Spacing)
            {
                var left = tokens.LastOrDefault(token => token.End == range.Start && token.Length > 0);
                var right = tokens.FirstOrDefault(token => token.Start == range.End && token.Length > 0);
                var reason = SpacingReason(candidate, tokens, left, right);
                var context = left is not null && right is not null ? $"{left.Form} + {right.Form}" : null;
                yield return candidate with { Reason = reason, Context = context };
            }
            else
            {
                yield return candidate;
            }
        }
    }

    private static SuggestionReason SpacingReason(Candidate candidate, IReadOnlyList<Morpheme> tokens,
        Morpheme? left, Morpheme? right)
    {
        if (candidate.Range.Length > 0)
            return (right is not null && right.Tag.StartsWith('J') && left?.Tag is "NNG" or "NNP" or "NNB" or "NP" or "NR") ||
                IsNominalBunParticle(tokens, left, right)
                ? SuggestionReason.Particle : SuggestionReason.SingleMorpheme;
        if (left?.Tag == "MM" && right?.Tag is "NNG" or "NNB") return SuggestionReason.DeterminerNoun;
        if (left?.Tag == "NNG" && right?.Tag == "MM") return SuggestionReason.NounDeterminer;
        if (left?.Tag == "ETM" && right?.Tag is "NNG" or "NNB") return SuggestionReason.EndingNoun;
        if (left?.Tag == "MAG") return SuggestionReason.Adverb;
        if ((left is { Tag: "EC", Form: "고" } && right?.Tag == "VX") ||
            IsRequiredHaAuxiliary(left, right) || IsRequiredDerivedAuxiliarySpacing(tokens, left, right))
            return SuggestionReason.Auxiliary;
        if ((left is { Tag: "NNB", Form: "수" } && right?.Tag == "VA") ||
            (right is not null && IsPredicate(right) && IsRequiredDependentNounBoundary(left, right)))
            return SuggestionReason.DependentNoun;
        return SuggestionReason.WordBoundary;
    }

    [GeneratedRegex("""
        (?: '(?<literal>[^'\r\n]+)' | "(?<literal>[^"\r\n]+)" | ‘(?<literal>[^’\r\n]+)’ | “(?<literal>[^”\r\n]+)” )
        \s*(?: 이?라고\s+(?:잘못\s+)?(?:쓰|썼|적|기재)
             | 이?라는\s+(?:표기|표현|단어|글자|문구|오타|말이\s+적혀) )
        """, RegexOptions.IgnorePatternWhitespace | RegexOptions.CultureInvariant)]
    private static partial Regex WrittenQuotation();

    private static readonly HashSet<string> JoinedDemonstratives =
        ["그때", "이때", "저때", "그다음", "이날", "그날", "그해", "그달", "이곳", "그곳", "저곳", "그동안", "그사이"];

    private static readonly HashSet<string> IndependentAdverbs =
        ["너무", "아주", "정말", "다시", "지금", "내일", "오늘", "빨리", "그냥", "이미", "아직", "제대로"];

    private static bool IsPredicate(Morpheme token) =>
        token.Tag.StartsWith("VV", StringComparison.Ordinal) ||
        token.Tag.StartsWith("VA", StringComparison.Ordinal);

    private static bool IsNegativeAdverbBeforePredicate(Morpheme adverb, Morpheme predicate) =>
        adverb is { Tag: "MAG", Form: "안", TypoCost: 0 } &&
        IsPredicate(predicate) && predicate.Form != "되";

    // A physical subtitle line may end an utterance even if another line in
    // the same cue biases the morphology toward a continuation.
    private static bool IsAtUtteranceEnd(AnalysisText analysis, int end)
    {
        var trailing = analysis.Text.AsSpan(end).TrimStart();
        return trailing.IsEmpty || char.IsPunctuation(trailing[0]) ||
            analysis.LineBeforeBreak(end) is not null;
    }

    // -거야 is not a joined sentence ending even if Kiwi proposes an EF
    // analysis. Require the actual dependent noun and copula analysis.
    internal static bool IsRequiredGeoCopulaBoundary(string text, IReadOnlyList<Morpheme> tokens, int boundary)
    {
        if (boundary <= 0 || boundary >= text.Length || text[boundary] != '거' ||
            !tokens.Any(token => token.End == boundary && token.Tag == "ETM" && token.TypoCost == 0) ||
            !tokens.Any(token => token.Start == boundary &&
                token is { Tag: "NNB", Form: "거", Length: 1, TypoCost: 0 }) ||
            !tokens.Any(token => token.Start >= boundary && token.Start <= boundary + 1 &&
                token is { Tag: "VCP", Form: "이", TypoCost: 0 }))
            return false;

        var suffix = text.AsSpan(boundary + 1);
        return suffix.StartsWith("야", StringComparison.Ordinal) ||
            suffix.StartsWith("예요", StringComparison.Ordinal) ||
            suffix.StartsWith("에요", StringComparison.Ordinal) ||
            suffix.StartsWith("죠", StringComparison.Ordinal) ||
            suffix.StartsWith("다", StringComparison.Ordinal);
    }

    // A line break inside a noun phrase + relative clause is layout, not a
    // sentence boundary. Leave ordinary line-final -걸/-게 and speaker changes
    // protected; the top-N ending check still applies independently.
    private static bool ContinuesWithRelativeClause(string text, IReadOnlyList<Morpheme> tokens,
        int boundary, int end)
    {
        var subject = text[boundary] == '게';
        if (!tokens.Any(token => token.Start == boundary && token.End == end && token.TypoCost == 0 &&
            (subject ? token is { Tag: "JKS", Form: "이" } :
                token is { Tag: "JKO", Form: "ᆯ" or "ㄹ" })))
            return false;

        var next = end;
        while (next < text.Length && char.IsWhiteSpace(text[next])) next++;
        if (next == end || next >= text.Length || !IsHangul(text[next])) return false;

        var predicate = tokens.FirstOrDefault(token => token.Start == next &&
            token.TypoCost == 0 && IsPredicate(token));
        if (predicate is null || (subject && predicate.Form is not ("많" or "적" or "있" or "없")))
            return false;

        // For -게, limit the override to subject + quantity/existence
        // predicates (경험할 게 많은, 볼 게 없는). Other line-final promises
        // remain guarded even if the following line happens to be adnominal.
        return tokens.Any(ending => ending.Tag == "ETM" && ending.TypoCost == 0 &&
            ending.Start >= predicate.Start && ending.Start <= predicate.End &&
            tokens.Any(noun => noun.Start >= ending.End && noun.Tag is "NNG" or "NNB" &&
                text.AsSpan(ending.End, noun.Start - ending.End).IndexOfAnyExcept(' ') < 0));
    }

    // These are ambiguity signals, not unconditional spelling rules. Keep
    // the suggestions available when the user explicitly includes ambiguous ones.
    internal static bool IsRiskyJoinedBoundary(AnalysisText analysis, IReadOnlyList<Morpheme> tokens,
        Candidate candidate)
    {
        var text = analysis.Text;
        var boundary = candidate.Range.Start;
        if (candidate.Kind != IssueKind.Spacing || candidate.Range.Length != 0 ||
            candidate.Replacement != " " || boundary <= 0 || boundary >= text.Length)
            return false;

        var left = tokens.LastOrDefault(token => token.End == boundary && token.Length > 0);
        var right = tokens.FirstOrDefault(token => token.Start == boundary && token.Length > 0);
        if (left is null || right is null) return false;

        // Elapsed time takes a completed-action modifier (-은/-ㄴ 지).
        // Present -는지 can remain an indirect question even with no EC alternative.
        if (left is { Tag: "ETM", Form: "는" } && right is { Tag: "NNB", Form: "지" })
            return true;

        // These joined forms can be pronouns (이걸로). Do not force a
        // determiner/noun split in normal mode.
        if (left is { Tag: "MM", Form: "이" or "그" or "저", TypoCost: 0 } &&
            right.Tag is "NNG" or "NNB" && right.Length == 1 &&
            text[boundary] is '거' or '걸' or '게' or '건' &&
            left.Length == 1 && text[boundary - 1].ToString() == left.Form)
            return true;

        if (left.Tag == "ETM" && right.Tag == "NNB" &&
            (right.Form is "거" or "것" or "걸" or "게") &&
            (text[boundary] == '걸' || (text[boundary] == '게' && (left.Form is "ᆯ" or "ㄹ" or "을"))))
        {
            var end = boundary + 1;
            if (end < text.Length && text[end] == '요') end++;
            if (IsAtUtteranceEnd(analysis, end) &&
                !(analysis.LineBeforeBreak(end) is not null &&
                    ContinuesWithRelativeClause(text, tokens, boundary, end)))
                return true;
        }

        if (left is { Tag: "EC" or "EF", Form: "고" } && right.Form == "말" &&
            text.AsSpan(boundary).StartsWith("말고", StringComparison.Ordinal) &&
            IsAtUtteranceEnd(analysis, boundary + 2))
            return true;

        // -을 만하다 may be written together; splitting only before 만
        // can also leave an existing erroneous space before 하다 untouched.
        if (left.Tag == "ETM" && right is { Tag: "NNB", Form: "만" } &&
            tokens.Any(token => token.Form == "하" && token.Start >= right.End &&
                token.Start < text.Length &&
                text.AsSpan(right.End, token.Start - right.End).IndexOfAnyExcept(' ') < 0))
            return true;

        // A connective vowel followed by another predicate can be a compound
        // verb even if no intact analysis appears in the model's top N. Keep
        // clear non-auxiliary 보이다/지내다 constructions (멋져 보이다, 갇혀 지내다).
        return candidate.Reason == SuggestionReason.WordBoundary &&
            left is { Tag: "EC", Form: "아" or "어" or "여" } &&
            IsPredicate(right) && right.Form is not ("보이" or "지내");
    }

    // Only join a detached particle if the remaining letters in its written
    // word are attached particles too (에게도, 에서는).
    private static bool HasParticleTail(string text, IReadOnlyList<Morpheme> tokens, Morpheme particle)
    {
        var end = particle.End;
        while (end < text.Length && char.IsLetterOrDigit(text[end]))
        {
            var next = tokens.FirstOrDefault(t => t.Start == end && t.Length > 0 && t.Tag.StartsWith('J'));
            if (next is null) return false;
            end = next.End;
        }
        return true;
    }

    private static bool IsReliableSpacing(string text, IReadOnlyList<Morpheme> tokens, Candidate candidate)
    {
        var gap = candidate.Range;
        if (gap.Start <= 0 || gap.End >= text.Length ||
            !IsHangul(text[gap.Start - 1]) || !IsHangul(text[gap.End]))
        {
            return false;
        }

        var left = tokens.LastOrDefault(token => token.End == gap.Start && token.Length > 0);
        var right = tokens.FirstOrDefault(token => token.Start == gap.End && token.Length > 0);

        // Keep existing optional auxiliary spacing. Allow a merge only for a
        // particle/ending attached to its stem or a single analyzed morpheme.
        if (gap.Length > 0)
        {
            return candidate.Replacement.Length == 0 &&
                ((left is not null && right is not null &&
                    right.Tag.StartsWith('J') && left.Tag is "NNG" or "NNP" or "NNB" or "NP" or "NR" &&
                    HasParticleTail(text, tokens, right)) ||
                 IsNominalBunParticle(tokens, left, right) ||
                 tokens.Any(token => token.Start < gap.Start && token.End > gap.End && token.TypoCost == 0));
        }

        if (candidate.Replacement != " " ||
            tokens.Any(token => token.Start < gap.Start && gap.Start < token.End) ||
            left is null || right is null || left.Start < 0 || right.End > text.Length)
        {
            return false;
        }

        // Protect valid fused demonstratives, and don't mask a spelling error
        // with a misleading insertion (such as '몇 일' or '왠 일').
        if (left.Tag == "MM" && right.Tag is "NNG" or "NNB")
        {
            return !JoinedDemonstratives.Contains(text[left.Start..right.End]) &&
                left.Form != "왠" && !(left.Form == "몇" && right.Form == "일");
        }

        // A noun followed by a determiner and its noun is a word boundary. This
        // also covers a corrected noun immediately before the inserted space.
        if (left.Tag == "NNG" && right.Tag == "MM" &&
            tokens.Any(token => token.Start == right.End && token.Tag is "NNG" or "NNB"))
        {
            return true;
        }

        var predicate = IsPredicate(right);
        var derivedPredicate = right.Tag is "NNG" or "XR" &&
            tokens.Any(token => token.Start == right.End && token.Tag is "XSV" or "XSA");
        var modifiedDependentNoun = left.Tag == "NNB" &&
            tokens.Any(token => token.Tag == "MM" && token.End <= left.Start &&
                text.AsSpan(token.End, left.Start - token.End).IndexOfAnyExcept(' ') < 0);

        // A particle can establish a word boundary before the negative adverb
        // even when the input is missing the spaces on both sides of it.
        if (left.Tag.StartsWith('J') && right is { Tag: "MAG", Form: "안" } &&
            tokens.Any(token => token.Start >= right.End &&
                text.AsSpan(right.End, token.Start - right.End).IndexOfAnyExcept(' ') < 0 &&
                IsNegativeAdverbBeforePredicate(right, token)))
        {
            return true;
        }

        return ((left.Tag is "EC" or "EF" || left.Tag.StartsWith('J') || modifiedDependentNoun) &&
                (predicate || derivedPredicate)) ||
            (left.Tag == "ETM" && right.Tag is "NNG" or "NNB" && !derivedPredicate &&
             !tokens.Any(token => token.Start == right.End && token.Tag == "XSA")) ||
            (left.Tag == "MAG" && IndependentAdverbs.Contains(left.Form) && (predicate || right.Tag == "MAG")) ||
            (IsNegativeAdverbBeforePredicate(left, right) &&
             (left.Start == 0 || !IsHangul(text[left.Start - 1]) ||
              tokens.Any(token => token.End == left.Start && token.Tag.StartsWith('J')))) ||
            (left is { Tag: "MAG", Form: "같이" } && predicate && right.Form != "하" &&
             (left.Start == 0 || !IsHangul(text[left.Start - 1]))) ||
            (left is { Tag: "EC", Form: "고" } && right.Tag == "VX" && right.Form is "싶" or "있") ||
            IsRequiredHaAuxiliary(left, right) || IsRequiredDerivedAuxiliarySpacing(tokens, left, right) ||
            IsRequiredDependentNounBoundary(left, right) ||
            IsRequiredNegativeCopulaBoundary(left, right) ||
            IsRequiredAdverbBoundary(left, right) ||
            (left is { Tag: "NNB", Form: "수" } && right.Tag == "VA" && right.Form is "있" or "없" &&
             tokens.Any(token => token.Tag == "ETM" && token.End <= left.Start &&
                 text.AsSpan(token.End, left.Start - token.End).IndexOfAnyExcept(' ') < 0));
    }
}
