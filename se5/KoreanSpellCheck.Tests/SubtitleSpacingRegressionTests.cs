namespace SubtitleEdit.Plugins.KoreanSpellCheck.Tests;

public sealed class SubtitleSpacingRegressionTests
{
    [Fact]
    public void PreservesCompoundButStillSeparatesDependentNoun()
    {
        const string text = "얹혀사는건";
        Morpheme[] tokens =
        [
            new(0, 2, "얹히", "VV", 0),
            new(1, 1, "어", "EC", 0),
            new(2, 1, "사", "VV", 0),
            new(3, 1, "는", "ETM", 0),
            new(4, 1, "거", "NNB", 0),
            new(4, 1, "ᆫ", "JX", 0),
        ];
        var analysis = Assert.Single(AnalysisText.FromCue(0, text));
        var suggestions = KiwiCandidates.Filter(text, tokens, KiwiCandidates.Spacing(text, "얹혀 사는 건"))
            .ToDictionary(candidate => candidate.Range.Start);
        // The compound verb boundary is only an ambiguous suggestion.
        Assert.True(KiwiCandidates.IsRiskyJoinedBoundary(analysis, tokens, suggestions[2]));
        Assert.False(KiwiCandidates.IsRiskyJoinedBoundary(analysis, tokens, suggestions[4]));
        Assert.Equal(SuggestionReason.EndingNoun, suggestions[4].Reason);
    }

    [Theory]
    [InlineData("다시한번", 2)]
    [InlineData("다시 한번", 3)]
    [InlineData("또다시 한번", 4)]
    public void DoesNotSplitOnceAfterDasi(string text, int start)
    {
        Morpheme[] tokens = [new(start, 1, "한", "MM", 0), new(start + 1, 1, "번", "NNB", 0)];
        var candidates = CorrectionDictionary.Apply(text, tokens, KiwiCandidates.Filter(text, tokens,
            [new("kiwi.spacing", IssueKind.Spacing, new(start + 1, 0), " ")]), CorrectionDictionary.Defaults());
        Assert.DoesNotContain(candidates, candidate => candidate.Range == new TextRange(start + 1, 0));
    }

    [Theory]
    [InlineData("동생 에게도", "도", "JX", true)]
    [InlineData("동생 에게곧", "곧", "MAG", false)]
    public void ChecksTheWholeDetachedParticle(string text, string tail, string tag, bool expected)
    {
        Morpheme[] tokens = [new(0, 2, "동생", "NNG", 0), new(3, 2, "에게", "JKB", 0), new(5, 1, tail, tag, 0)];
        var candidates = KiwiCandidates.Filter(text, tokens, KiwiCandidates.Spacing(text, text.Replace(" ", "")));
        Assert.Equal(expected, candidates.Any());
    }

    [Fact]
    public void StillSeparatesExplicitCount()
    {
        Morpheme[] tokens = [new(0, 1, "한", "MM", 0), new(1, 1, "번", "NNB", 0)];
        Assert.Single(KiwiCandidates.Filter("한번 쳐", tokens,
            KiwiCandidates.Spacing("한번 쳐", "한 번 쳐")));
    }

    [Theory]
    [InlineData("기쁠 뿐인|걸", "ᆫ", "ETM", "거", "NNB", true)]
    [InlineData("할|게.", "ᆯ", "ETM", "것", "NNB", true)]
    [InlineData("먹을|게요!", "을", "ETM", "것", "NNB", true)]
    [InlineData("그냥 다른 게임을 하는|게...", "는", "ETM", "것", "NNB", false)]
    [InlineData("예쁜|게...", "ᆫ", "ETM", "것", "NNB", false)]
    [InlineData("했던|게?", "던", "ETM", "것", "NNB", false)]
    [InlineData("갈|걸요?", "ᆯ", "ETM", "거", "NNB", true)]
    [InlineData("그가 말한|걸 알아.", "ᆫ", "ETM", "거", "NNB", false)]
    [InlineData("할|게\n그다음은 네 차례야.", "ᆯ", "ETM", "것", "NNB", true)]
    [InlineData("있고|말고\n다음 이야기", "고", "EC", "말", "VV", true)]
    [InlineData("안좋고|말고!", "고", "EC", "말", "VV", true)]
    [InlineData("먹고|말고는 네 자유야.", "고", "EC", "말", "VV", false)]
    [InlineData("멋져|보이더라.", "어", "EC", "보이", "VV", false)]
    [InlineData("그래|보여?", "어", "EC", "보이", "VV", false)]
    [InlineData("갇혀|지내는", "어", "EC", "지내", "VV", false)]
    [InlineData("되돌려|보내다", "어", "EC", "보내", "VV", true)]
    [InlineData("껴|앉은 모습", "어", "EC", "앉", "VV", true)]
    [InlineData("먹고|갔다.", "고", "EC", "가", "VV", false)]
    [InlineData("꿈에서|본", "에서", "JKB", "보", "VV", false)]
    [InlineData("이|걸로 비모는", "이", "MM", "걸", "NNG", true)]
    [InlineData("그|게 좋아", "그", "MM", "게", "NNG", true)]
    [InlineData("저|건 뭐야", "저", "MM", "건", "NNG", true)]
    [InlineData("이|책을 줘", "이", "MM", "책", "NNG", false)]
    public void ProtectsRiskyBoundariesWithoutSuppressingSafeOnes(string marked,
        string leftForm, string leftTag, string rightForm, string rightTag, bool expected)
    {
        var boundary = Assert.Single(AnalysisText.FromCue(0, marked)).Text.IndexOf('|');
        var analysis = Assert.Single(AnalysisText.FromCue(0, marked.Replace("|", "")));
        Morpheme[] tokens =
        [
            new(boundary - 1, 1, leftForm, leftTag, 0),
            new(boundary, 1, rightForm, rightTag, 0),
        ];
        var candidate = new Candidate("kiwi.spacing", IssueKind.Spacing, new(boundary, 0), " ",
            leftTag == "ETM" ? SuggestionReason.EndingNoun : SuggestionReason.WordBoundary);
        Assert.Equal(expected, KiwiCandidates.IsRiskyJoinedBoundary(analysis, tokens, candidate));
    }

    [Theory]
    [InlineData("꾸곤해", "곤", "EC", "VX", 0, true)]
    [InlineData("먹고는했다", "고는", "EC", "VX", 0, true)]
    [InlineData("읽곤 했다", "곤", "EC", "VX", 0, false)]
    [InlineData("꾸곤해", "곤", "EC", "VX", 1, false)]
    [InlineData("곤해", "곤", "NNG", "XSA", 0, false)]
    [InlineData("궁금해하다", "어", "EC", "VX", 0, false)]
    public void RequiresHabitualAuxiliarySpacing(string text, string ending, string endingTag,
        string auxiliaryTag, float typoCost, bool expected)
    {
        var start = ending == "어" ? 2 : text.IndexOf(ending, StringComparison.Ordinal);
        var boundary = start + ending.Length;
        var auxiliaryStart = boundary < text.Length && text[boundary] == ' ' ? boundary + 1 : boundary;
        Morpheme[] tokens = [new(start, ending.Length, ending, endingTag, typoCost),
            new(auxiliaryStart, 1, "하", auxiliaryTag, 0)];

        var candidates = KiwiCandidates.Filter(text, tokens,
            KiwiCandidates.RequiredAuxiliarySpacing(tokens)).ToArray();
        if (expected)
        {
            var candidate = Assert.Single(candidates);
            Assert.Equal(new TextRange(boundary, 0), candidate.Range);
            Assert.Equal(SuggestionReason.Auxiliary, candidate.Reason);
        }
        else
            Assert.Empty(candidates);
    }

    [Theory]
    [InlineData("VV")]
    [InlineData("VX")]
    public void RequiresSpacingBeforeBodaAfterLongDerivedPredicate(string tag)
    {
        const string text = "분해해본다고";
        var analysis = Assert.Single(AnalysisText.FromCue(0, text));
        Morpheme[] tokens = [new(0, 2, "분해", "NNG", 0), new(2, 1, "하", "XSV", 0),
            new(2, 1, "어", "EC", 0), new(3, 1, "보", tag, 0), new(3, 3, "ᆫ다고", "EC", 0)];
        var candidate = Assert.Single(KiwiCandidates.Filter(text, tokens,
            KiwiCandidates.RequiredAuxiliarySpacing(tokens)));
        Assert.Equal(3, candidate.Range.Start);
        Assert.Equal(SuggestionReason.Auxiliary, candidate.Reason);
        Assert.False(KiwiCandidates.IsRiskyJoinedBoundary(analysis, tokens, candidate));
    }

    [Fact]
    public void DoesNotForceOptionalSpacingAfterShortDerivedPredicate()
    {
        Morpheme[] tokens = [new(0, 1, "말", "NNG", 0), new(1, 1, "하", "XSV", 0),
            new(1, 1, "어", "EC", 0), new(2, 1, "보", "VX", 0), new(2, 1, "아", "EF", 0)];
        Assert.Empty(KiwiCandidates.RequiredAuxiliarySpacing(tokens));
    }

    [Theory]
    [InlineData("프린트되어있는데", "프린트", "되", 2, "있", "VX")]
    [InlineData("프린트되어있는데", "프린트", "되", 2, "있", "VA")]
    [InlineData("연결돼있다", "연결", "되", 1, "있", "VX")]
    [InlineData("저장되어있다", "저장", "되", 2, "있", "VX")]
    [InlineData("설명해주다", "설명", "하", 1, "주", "VX")]
    [InlineData("준비해두다", "준비", "하", 1, "두", "VV")]
    [InlineData("정리해놓다", "정리", "하", 1, "놓", "VX")]
    [InlineData("발사해버린", "발사", "하", 1, "버리", "VX")]
    [InlineData("말하여보다", "말", "하", 2, "보", "VX")]
    public void RequiresSpacingAfterLongDerivedPredicate(string text, string root, string suffix,
        int conjugationLength, string auxiliary, string tag)
    {
        var boundary = root.Length + conjugationLength;
        var analysis = Assert.Single(AnalysisText.FromCue(0, text));
        Morpheme[] tokens =
        [
            new(0, root.Length, root, "NNG", 0),
            new(root.Length, 1, suffix, "XSV", 0),
            new(boundary - 1, 1, text[boundary - 1] == '여' ? "여" : "어", "EC", 0),
            new(boundary, auxiliary.Length, auxiliary, tag, 0),
        ];
        var candidate = Assert.Single(KiwiCandidates.Filter(text, tokens,
            KiwiCandidates.RequiredAuxiliarySpacing(tokens)));
        Assert.Equal(boundary, candidate.Range.Start);
        Assert.Equal(SuggestionReason.Auxiliary, candidate.Reason);
        Assert.False(KiwiCandidates.IsRiskyJoinedBoundary(analysis, tokens, candidate));
    }

    [Theory]
    [InlineData("프린트되어있다", "프린트되", 4, 5, "있")]
    [InlineData("준비해두다", "준비하", 3, 3, "두")]
    public void RecognizesLexicalizedDerivedPredicate(string text, string stem, int length,
        int boundary, string auxiliary)
    {
        Morpheme[] tokens = [new(0, length, stem, "VV", 0),
            new(boundary - 1, 1, "어", "EC", 0), new(boundary, 1, auxiliary, "VX", 0)];
        var candidate = Assert.Single(KiwiCandidates.Filter(text, tokens,
            KiwiCandidates.RequiredAuxiliarySpacing(tokens)));
        Assert.Equal(boundary, candidate.Range.Start);
        Assert.Equal(SuggestionReason.Auxiliary, candidate.Reason);
    }

    [Fact]
    public void DoesNotForceSpacingInsideOptionalOrJoinedForms()
    {
        Morpheme[] simple = [new(0, 1, "되", "VV", 0), new(1, 1, "어", "EC", 0),
            new(2, 1, "있", "VX", 0)];
        Assert.Empty(KiwiCandidates.RequiredAuxiliarySpacing(simple));

        Morpheme[] shortDerived = [new(0, 1, "일", "NNG", 0), new(1, 1, "하", "XSV", 0),
            new(1, 1, "어", "EC", 0), new(2, 1, "두", "VX", 0)];
        Assert.Empty(KiwiCandidates.RequiredAuxiliarySpacing(shortDerived));

        Morpheme[] adjective = [new(0, 2, "궁금", "XR", 0), new(2, 1, "하", "XSA", 0),
            new(2, 1, "어", "EC", 0), new(3, 1, "하", "VX", 0)];
        Assert.Empty(KiwiCandidates.RequiredAuxiliarySpacing(adjective));

        Morpheme[] alreadySpaced = [new(0, 2, "설명", "NNG", 0), new(2, 1, "하", "XSV", 0),
            new(2, 1, "어", "EC", 0), new(4, 1, "주", "VX", 0)];
        Assert.Empty(KiwiCandidates.RequiredAuxiliarySpacing(alreadySpaced));
    }

    [Theory]
    [InlineData("줄알았고", "줄", "NNB", "알", "VV", true)]
    [InlineData("줄몰랐다", "줄", "NNB", "모르", "VV", true)]
    [InlineData("거좀", "거", "NNB", "좀", "MAG", true)]
    [InlineData("거같아", "거", "NNB", "같", "VA", true)]
    [InlineData("것같아", "것", "NNB", "같", "VA", true)]
    [InlineData("줄였다", "줄", "VV", "이", "XSV", false)]
    [InlineData("줄 알아", "줄", "NNB", "알", "VV", false)]
    [InlineData("줄기", "줄", "NNB", "기", "NNG", false)]
    public void GeneratesReliableSpacingAfterDependentNoun(string text, string leftForm, string leftTag,
        string rightForm, string rightTag, bool expected)
    {
        int boundary = text[1] == ' ' ? 2 : 1;
        Morpheme[] tokens = [new(0, 1, leftForm, leftTag, 0), new(boundary, 1, rightForm, rightTag, 0)];
        var candidates = KiwiCandidates.Filter(text, tokens,
            KiwiCandidates.RequiredDependentNounSpacing(tokens)).ToArray();
        if (expected)
        {
            var candidate = Assert.Single(candidates);
            Assert.Equal(new TextRange(boundary, 0), candidate.Range);
            Assert.Equal(" ", candidate.Replacement);
        }
        else
            Assert.Empty(candidates);
    }

    [Theory]
    [InlineData("게아니야", "이", "JKC", "아니", "VCN", 0, true)]
    [InlineData("가아니다", "가", "JKC", "아니", "VCN", 0, true)]
    [InlineData("이 아니라", "이", "JKC", "아니", "VCN", 0, false)]
    [InlineData("게아니야", "이", "JKC", "아니", "VCN", 1, false)]
    [InlineData("게아니야", "이", "JKS", "아니", "VCN", 0, false)]
    [InlineData("이거야", "이", "VCP", "거", "NNB", 0, false)]
    public void RequiresSpacingBeforeNegativeCopula(string text, string leftForm, string leftTag,
        string rightForm, string rightTag, float typoCost, bool expected)
    {
        var boundary = text[1] == ' ' ? 2 : 1;
        Morpheme[] tokens = [new(0, 1, leftForm, leftTag, 0),
            new(boundary, rightForm.Length, rightForm, rightTag, typoCost)];
        var candidates = KiwiCandidates.Filter(text, tokens,
            KiwiCandidates.RequiredWordBoundarySpacing(tokens)).ToArray();
        if (expected)
        {
            var candidate = Assert.Single(candidates);
            Assert.Equal(new TextRange(boundary, 0), candidate.Range);
            Assert.Equal(SuggestionReason.WordBoundary, candidate.Reason);
        }
        else
            Assert.Empty(candidates);
    }

    [Theory]
    [InlineData("는|그저", "는", "JX", "그저", "MAG", true)]
    [InlineData("가|정말", "가", "JKS", "정말", "MAG", true)]
    [InlineData("를|그냥", "를", "JKO", "그냥", "MAG", true)]
    [InlineData("그저|별일", "그저", "MAG", "별일", "NNG", true)]
    [InlineData("정말|사람", "정말", "MAG", "사람", "NNG", true)]
    [InlineData("별일|없이", "별일", "NNG", "없이", "MAG", true)]
    [InlineData("이유|없이", "이유", "NNG", "없이", "MAG", true)]
    [InlineData("문제|없이", "문제", "NNG", "없이", "MAG", true)]
    [InlineData("없이|살고", "없이", "MAG", "살", "VV", true)]
    [InlineData("그저|바라봐", "그저", "MAG", "바라보", "VV", true)]
    [InlineData("끝|없이", "끝", "NNG", "없이", "MAG", false)]
    [InlineData("틀림|없이", "틀림", "NNG", "없이", "MAG", false)]
    [InlineData("끊임|없이", "끊임", "NNG", "없이", "MAG", false)]
    [InlineData("그저|께", "그저", "MAG", "께", "NNG", false)]
    [InlineData("다시|마", "다시", "MAG", "마", "NNG", false)]
    [InlineData("없이|하다", "없이", "MAG", "하", "VV", false)]
    [InlineData("비디오|게임", "비디오", "NNG", "게임", "NNG", false)]
    [InlineData("게임|하다", "게임", "NNG", "하", "VV", false)]
    public void GeneratesOnlyReliableAdverbBoundaries(string marked, string leftForm, string leftTag,
        string rightForm, string rightTag, bool expected)
    {
        var boundary = marked.IndexOf('|');
        var text = marked.Replace("|", "");
        Morpheme[] tokens = [new(0, boundary, leftForm, leftTag, 0),
            new(boundary, Math.Min(rightForm.Length, text.Length - boundary), rightForm, rightTag, 0)];

        var candidates = KiwiCandidates.Filter(text, tokens,
            KiwiCandidates.RequiredWordBoundarySpacing(tokens)).ToArray();
        if (expected)
        {
            var candidate = Assert.Single(candidates);
            Assert.Equal(new TextRange(boundary, 0), candidate.Range);
            Assert.True(KiwiCandidates.IsRequiredAdverbBoundary(tokens, boundary));
        }
        else
            Assert.Empty(candidates);
    }

    [Fact]
    public void DoesNotGenerateAdverbGapForTypoOrExistingSpace()
    {
        Morpheme[] fuzzy = [new(0, 1, "는", "JX", 0), new(1, 2, "그저", "MAG", 1)];
        Morpheme[] spaced = [new(0, 1, "는", "JX", 0), new(2, 2, "그저", "MAG", 0)];
        Assert.Empty(KiwiCandidates.RequiredWordBoundarySpacing(fuzzy));
        Assert.Empty(KiwiCandidates.RequiredWordBoundarySpacing(spaced));
    }

    [Fact]
    public void ReplaysLoggedBoundariesFromUnspacedSubtitleSample()
    {
        // Replay Kiwi 0.25.0 tokens from the four-cue CSV without a native
        // library. Previously accepted gaps stand in for the model projection.
        (string Original, string PreviouslySpaced, string Expected, Morpheme[] Tokens)[] cases =
        [
            ("나는그저별일없이살고싶었던것뿐인데",
                "나는그저별일없이살고 싶었던 것뿐인데",
                "나는 그저 별일 없이 살고 싶었던 것뿐인데",
                [
                    new(0, 1, "나", "NP", 0),
                    new(1, 1, "는", "JX", 0),
                    new(2, 2, "그저", "MAG", 0),
                    new(4, 2, "별일", "NNG", 0),
                    new(6, 2, "없이", "MAG", 0),
                    new(8, 1, "살", "VV", 0),
                    new(9, 1, "고", "EC", 0),
                    new(10, 1, "싶", "VX", 0),
                    new(11, 1, "었", "EP", 0),
                    new(12, 1, "던", "ETM", 0),
                    new(13, 1, "것", "NNB", 0),
                    new(14, 1, "뿐", "JX", 0),
                    new(15, 1, "이", "VCP", 0),
                    new(15, 2, "ᆫ데", "EC", 0),
                ]),
            ("사라지는꿈을꾸곤해",
                "사라지는 꿈을 꾸곤해",
                "사라지는 꿈을 꾸곤 해",
                [
                    new(0, 3, "사라지", "VV", 0),
                    new(3, 1, "는", "ETM", 0),
                    new(4, 1, "꿈", "NNG", 0),
                    new(5, 1, "을", "JKO", 0),
                    new(6, 1, "꾸", "VV", 0),
                    new(7, 1, "곤", "EC", 0),
                    new(8, 1, "하", "VX", 0),
                    new(8, 1, "어", "EF", 0),
                ]),
            ("착한건나쁜게아니야",
                "착한 건 나쁜 게아니야",
                "착한 건 나쁜 게 아니야",
                [
                    new(0, 2, "착하", "VA", 0),
                    new(1, 1, "ᆫ", "ETM", 0),
                    new(2, 1, "거", "NNB", 0),
                    new(2, 1, "ᆫ", "JX", 0),
                    new(3, 2, "나쁘", "VA", 0),
                    new(4, 1, "ᆫ", "ETM", 0),
                    new(5, 1, "것", "NNB", 0),
                    new(5, 1, "이", "JKC", 0),
                    new(6, 2, "아니", "VCN", 0),
                    new(8, 1, "야", "EF", 0),
                ]),
            ("비디오게임하고싶은사람?",
                "비디오게임하고 싶은 사람?",
                "비디오게임하고 싶은 사람?",
                [
                    new(0, 3, "비디오", "NNG", 0),
                    new(3, 2, "게임", "NNG", 0),
                    new(5, 1, "하", "VV", 0),
                    new(6, 1, "고", "EC", 0),
                    new(7, 1, "싶", "VX", 0),
                    new(8, 1, "은", "ETM", 0),
                    new(9, 2, "사람", "NNG", 0),
                    new(11, 1, "?", "SF", 0),
                ]),
        ];

        foreach (var example in cases)
        {
            var candidates = KiwiCandidates.Spacing(example.Original, example.PreviouslySpaced)
                .Union(KiwiCandidates.RequiredAuxiliarySpacing(example.Tokens))
                .Union(KiwiCandidates.RequiredWordBoundarySpacing(example.Tokens));
            var accepted = KiwiCandidates.Filter(example.Original, example.Tokens, candidates)
                .OrderByDescending(candidate => candidate.Range.Start);
            var actual = example.Original;
            foreach (var candidate in accepted)
                actual = actual.Insert(candidate.Range.Start, candidate.Replacement);
            Assert.Equal(example.Expected, actual);
        }
    }

    [Theory]
    [InlineData("탈거야", true)]
    [InlineData("탈거다", true)]
    [InlineData("탈거예요", true)]
    [InlineData("탈걸", false)]
    [InlineData("탈게", false)]
    [InlineData("탈거든", false)]
    public void RecognizesRequiredDependentGeoSpacing(string text, bool expected)
    {
        Morpheme[] tokens = [new(0, 1, "ᆯ", "ETM", 0), new(1, 1, "거", "NNB", 0),
            new(2, 0, "이", "VCP", 0)];
        Assert.Equal(expected, KiwiCandidates.IsRequiredGeoCopulaBoundary(text, tokens, 1));
    }

    [Theory]
    [InlineData("흡수하는걸\n막는 방법은", false)]
    [InlineData("흡수하는걸\n- 막는 방법은", true)]
    [InlineData("흡수하는걸\n막아!", true)]
    public void DistinguishesRelativeClauseContinuationFromSeparateUtterances(string text, bool expected)
    {
        var analysis = AnalysisText.FromCue(0, text).First();
        var next = analysis.Text.IndexOf('막');
        var tokens = new List<Morpheme>
        {
            new(3, 1, "는", "ETM", 0), new(4, 1, "거", "NNB", 0),
            new(4, 1, "ᆯ", "JKO", 0),
        };
        if (next >= 0)
            tokens.Add(new(next, 1, "막", "VV", 0));
        if (analysis.Text.Contains("막는 방법"))
        {
            tokens.Add(new(next + 1, 1, "는", "ETM", 0));
            tokens.Add(new(next + 3, 2, "방법", "NNG", 0));
        }
        var candidate = new Candidate("kiwi.spacing", IssueKind.Spacing, new(4, 0), " ",
            SuggestionReason.EndingNoun);
        Assert.Equal(expected, KiwiCandidates.IsRiskyJoinedBoundary(analysis, tokens, candidate));
    }

    [Theory]
    [InlineData("경험할게\n많은 어린아이", "많", true, false)]
    [InlineData("경험할게\n많은 어린아이", "많", false, true)]
    [InlineData("경험할게.\n많은 어린아이", "많", true, true)]
    [InlineData("경험할게\n- 많은 어린아이", "많", true, true)]
    [InlineData("경험할게\n좋은 어린아이", "좋", true, true)]
    public void AllowsGeSubjectContinuationOnlyWithNarrowEvidence(string text, string predicate,
        bool subject, bool expected)
    {
        var analysis = AnalysisText.FromCue(0, text).First();
        var next = analysis.Text.IndexOf(predicate, StringComparison.Ordinal);
        var tokens = new List<Morpheme>
        {
            new(2, 1, "ᆯ", "ETM", 0), new(3, 1, "것", "NNB", 0),
        };
        if (subject) tokens.Add(new(3, 1, "이", "JKS", 0));
        if (next >= 0)
        {
            tokens.Add(new(next, 1, predicate, "VA", 0));
            tokens.Add(new(next + 1, 1, "은", "ETM", 0));
            tokens.Add(new(next + 3, 4, "어린아이", "NNG", 0));
        }
        var candidate = new Candidate("kiwi.spacing", IssueKind.Spacing, new(3, 0), " ",
            SuggestionReason.EndingNoun);
        Assert.Equal(expected, KiwiCandidates.IsRiskyJoinedBoundary(analysis, tokens, candidate));
    }

    [Theory]
    [InlineData("할만하다", 2)]
    [InlineData("할만 하다", 3)]
    public void TreatsIncompleteManhadaSplitAsAmbiguous(string text, int haStart)
    {
        var analysis = Assert.Single(AnalysisText.FromCue(0, text));
        Morpheme[] tokens = [new(0, 1, "ᆯ", "ETM", 0), new(1, 1, "만", "NNB", 0),
            new(haStart, 1, "하", "VV", 0)];
        var candidate = new Candidate("kiwi.spacing", IssueKind.Spacing, new(1, 0), " ",
            SuggestionReason.EndingNoun);
        Assert.True(KiwiCandidates.IsRiskyJoinedBoundary(analysis, tokens, candidate));
    }

    [Theory]
    [InlineData("꿰...")]
    [InlineData("꿰…")]
    [InlineData("말 그대로 꿰...")]
    public void PreservesSingleSyllableInterruptedByEllipsis(string text)
    {
        var token = new Morpheme(text.IndexOf('꿰'), 1, "꽤", "MAG", 1);
        Assert.Empty(KiwiCandidates.Typos(text, [token]));
    }

    [Fact]
    public void StillCorrectsOrdinaryTyposBeforeEllipsis()
    {
        Assert.Single(KiwiCandidates.Typos("그떄...", [new Morpheme(0, 2, "그때", "NNG", 1)]));
        Assert.Single(KiwiCandidates.Typos("꿰 많아", [new Morpheme(0, 1, "꽤", "MAG", 1)]));
    }

    [Theory]
    [InlineData("네가", "네", "나")]
    [InlineData("내가", "내", "너")]
    [InlineData("제가", "제", "저")]
    [InlineData("나를", "나", "너")]
    [InlineData("너희는", "너희", "우리")]
    [InlineData("우리도", "우리", "저희")]
    public void DoesNotChangeValidPersonalPronouns(string text, string original, string modelForm)
    {
        Morpheme[] tokens = [new(0, original.Length, modelForm, "NP", 0.5f),
            new(original.Length, 1, text[original.Length..], "JKS", 0.5f)];
        Assert.Empty(KiwiCandidates.Typos(text, tokens));
    }

    [Fact]
    public void StillCorrectsUnambiguousNonPronounTypos()
    {
        Morpheme[] tokens = [new(0, 3, "펜타곤", "NNP", 1)];
        Assert.Equal("펜타곤", Assert.Single(KiwiCandidates.Typos("팬타곤", tokens)).Replacement);
    }

    [Theory]
    [InlineData("찾앗을런지", "찾", "었", "았")]
    [InlineData("먹엇어", "먹", "았", "었")]
    [InlineData("먹앗어", "먹", "었", "었")]
    [InlineData("얇앗다", "얇", "었", "았")]
    [InlineData("찾았어", "찾", "었", null)]
    [InlineData("돕앗어", "돕", "었", null)]
    public void DoesNotIntroduceIncorrectPastEndingVowels(string text, string stem,
        string modelEnding, string? expected)
    {
        Morpheme[] tokens = [new(0, stem.Length, stem, "VV", 0),
            new(stem.Length, 1, modelEnding, "EP", 1)];
        var candidates = KiwiCandidates.Typos(text, tokens).ToArray();
        if (expected is null)
            Assert.Empty(candidates);
        else
            Assert.Equal(expected, Assert.Single(candidates).Replacement);
    }

    [Theory]
    [InlineData("거에요", "NNB", "VCP", true)]
    [InlineData("거에요", "NNB", "JKB", false)]
    [InlineData("아니에요", "VCN", "VCP", false)]
    public void CorrectsOnlyCopularGeoEyo(string text, string nounTag, string copulaTag, bool expected)
    {
        var start = text.Length - 2;
        Morpheme[] tokens = [new(0, start, text[..start], nounTag, 0),
            new(start, 0, "이", copulaTag, 0), new(start, 2, "에요", "EF", 0)];
        var candidates = KiwiCandidates.Typos(text, tokens).ToArray();
        if (expected)
            Assert.Equal("예요", Assert.Single(candidates).Replacement);
        else
            Assert.Empty(candidates);
    }

    [Theory]
    [InlineData("나 뿐이야", "나", "NP", true)]
    [InlineData("말 뿐이야", "말", "NNG", true)]
    [InlineData("것 뿐이야", "것", "NNB", true)]
    [InlineData("할 뿐이야", "ᆯ", "ETM", false)]
    public void JoinsBunOnlyAfterNominal(string text, string form, string tag, bool expected)
    {
        Morpheme[] tokens = [new(0, 1, form, tag, 0), new(2, 1, "뿐", "NNB", 0),
            new(3, 1, "이", "VCP", 0), new(4, 1, "야", "EF", 0)];
        var candidates = KiwiCandidates.Filter(text, tokens,
            KiwiCandidates.RequiredParticleSpacing(text, tokens)).ToArray();
        if (expected)
        {
            var candidate = Assert.Single(candidates);
            Assert.Equal(SuggestionReason.Particle, candidate.Reason);
            Assert.Equal(new TextRange(1, 1), candidate.Range);
            Assert.Equal("", candidate.Replacement);
        }
        else
            Assert.Empty(candidates);
    }

    [Fact]
    public void SeparatesJedaeroFromPredicate()
    {
        Morpheme[] tokens = [new(0, 3, "제대로", "MAG", 0), new(3, 1, "되", "VV", 0),
            new(3, 1, "ᆫ", "ETM", 0)];
        Assert.Single(KiwiCandidates.Filter("제대로된", tokens,
            KiwiCandidates.Spacing("제대로된", "제대로 된")));
    }

    [Theory]
    [InlineData("걱장마", "걱정 마", "Spelling")]
    [InlineData("걱정마", "걱정 마", "Spacing")]
    [InlineData("내꺼야", "내 거야", "Spelling")]
    public void BundledSubtitleRulesCorrectWholeExpressions(string original, string expected, string kind)
    {
        var defaults = CorrectionDictionary.Defaults();
        var result = Assert.Single(CorrectionDictionary.Apply(original, [], [], defaults));
        Assert.Equal(expected, result.Replacement);
        Assert.Equal(kind, result.Kind.ToString());
        Assert.Empty(CorrectionDictionary.Apply(expected, [], [], defaults));
    }

    [Fact]
    public void BundledRulesDoNotGloballyReplaceEyoOrKkeo()
    {
        foreach (var text in new[] { "아니에요", "집에요", "불을 꺼야 해", "내꺼야말로" })
            Assert.Empty(CorrectionDictionary.Apply(text, [], [], CorrectionDictionary.Defaults()));
    }

    [Theory]
    [InlineData("찾았을런지")]
    [InlineData("먹을른지")]
    public void BundledRulesCorrectMisspelledEulNeunJi(string original)
    {
        var defaults = CorrectionDictionary.Defaults();
        var result = Assert.Single(CorrectionDictionary.Apply(original, [], [], defaults));
        Assert.Equal(IssueKind.Spelling, result.Kind);
        Assert.Equal("을는지", result.Replacement);
        Assert.Equal(new TextRange(original.Length - 3, 3), result.Range);
        Assert.Empty(CorrectionDictionary.Apply(original[..result.Range.Start] + result.Replacement, [], [], defaults));
    }

    [Fact]
    public void EndingDictionaryRulesPreserveAdjacentTypoCorrection()
    {
        const string text = "찾앗을런지";
        Candidate typo = new("kiwi.basic-typo", IssueKind.Spelling, new TextRange(1, 1), "았");
        var results = CorrectionDictionary.Apply(text, [], [typo], CorrectionDictionary.Defaults());
        Assert.Equal(2, results.Count);
        Assert.Contains(typo, results);
        Assert.Contains(results, candidate => candidate.Range == new TextRange(2, 3) && candidate.Replacement == "을는지");
    }

    [Theory]
    [InlineData("그런지")]
    [InlineData("이런지")]
    [InlineData("런지 자세")]
    [InlineData("찾았을는지")]
    public void EndingDictionaryRulesPreserveOtherWords(string text)
    {
        Assert.Empty(CorrectionDictionary.Apply(text, [], [], CorrectionDictionary.Defaults()));
    }

    [Theory]
    [InlineData("다시한번", "다시 한번")]
    [InlineData("더이상", "더 이상")]
    [InlineData("전부다", "전부 다")]
    public void BundledSpacingRulesCorrectReliableExpressions(string original, string expected)
    {
        var result = Assert.Single(CorrectionDictionary.Apply(original, [], [], CorrectionDictionary.Defaults()));
        Assert.Equal(IssueKind.Spacing, result.Kind);
        Assert.Equal(expected, result.Replacement);
        Assert.Empty(CorrectionDictionary.Apply(expected, [], [], CorrectionDictionary.Defaults()));
    }
}
