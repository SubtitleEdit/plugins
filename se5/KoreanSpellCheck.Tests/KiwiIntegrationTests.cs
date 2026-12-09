using SubtitleEdit.Plugins.Shared;

namespace SubtitleEdit.Plugins.KoreanSpellCheck.Tests;

public sealed class KiwiIntegrationTests
{
    [KiwiFact]
    public void AttachesKiwiAnalysisToSuggestions()
    {
        var session = new SpellCheckSession(new PluginRequest
        {
            Subtitle = new PluginSubtitle
            {
                Paragraphs = [new PluginParagraph { Text = "그떄." }],
            },
        });

        var suggestion = Assert.Single(session.Check(default));
        var kiwi = Assert.IsType<KiwiAnalysis>(suggestion.Kiwi);

        Assert.NotEmpty(kiwi.Tokens);
        Assert.Equal(kiwi.BestScore, Assert.Single(kiwi.Alternatives).Score);
    }

    [KiwiFact]
    public void ReappliesDictionaryWithoutReopeningKiwi()
    {
        var session = new SpellCheckSession(new PluginRequest
        {
            Subtitle = new PluginSubtitle
            {
                Paragraphs = [new PluginParagraph { Text = "<i>오랫만이야!</i>" }],
            },
        });
        DictionaryEntry[] exclusions = [new(DictionaryAction.Exclude, "오랫만이야")];
        Assert.Empty(session.Check(default, dictionary: exclusions));

        var originalModelPath = Environment.GetEnvironmentVariable(Kiwi.ModelVariable);
        try
        {
            // A second initialization would fail before returning any suggestions.
            Environment.SetEnvironmentVariable(Kiwi.ModelVariable, Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString()));
            var restored = Assert.Single(session.Check(default));
            Assert.Equal("오랜만", restored.Candidate.Replacement);
            Assert.NotEqual(SuggestionReason.Dictionary, restored.Candidate.Reason);

            DictionaryEntry[] replacements = [new(DictionaryAction.Replace, "오랫만이야", "정말 오랜만이야")];
            var replacement = Assert.Single(session.Check(default, dictionary: replacements));
            Assert.Equal(SuggestionReason.Dictionary, replacement.Candidate.Reason);
            Assert.Equal("<i>정말 오랜만이야!</i>", session.Apply([replacement]).Subtitle!.Paragraphs![0].Text);
            Assert.Equal(restored, Assert.Single(session.Check(default)));
        }
        finally
        {
            Environment.SetEnvironmentVariable(Kiwi.ModelVariable, originalModelPath);
        }
    }

    [KiwiFact]
    public void AppliesDictionaryToInflectedExpression()
    {
        (string Original, string Corrected)[] examples =
        [
            ("몇일이야?", "며칠이야?"),
            ("되요. 다 됬어.", "돼요. 다 됐어."),
            ("그 일은 잘됬나?", "그 일은 잘됐나?"),
            ("안됬더라고.", "안됐더라고."),
            ("그 역활을 맡았어.", "그 역할을 맡았어."),
            ("틈틈히 책을 읽었어.", "틈틈이 책을 읽었어."),
            ("<i>김치를 담궈.</i>", "<i>김치를 담가.</i>"),
            ("나무를 베게 했다.", "나무를 베게 했다."),
            ("진짜아 다행이다.", "진짜아 다행이다."),
        ];
        var session = new SpellCheckSession(new PluginRequest
        {
            Subtitle = new PluginSubtitle
            {
                Paragraphs = examples.Select(example => new PluginParagraph { Text = example.Original }).ToList(),
            },
        });
        var results = session.Check(default, dictionary: CorrectionDictionary.Defaults())
            .Where(suggestion => suggestion.Candidate.RuleId == "dictionary.replace").ToArray();
        var suggestion = Assert.Single(results, item => item.Source.ParagraphIndex == 0);
        Assert.Equal("몇일", suggestion.Original);
        Assert.Equal("며칠", suggestion.Candidate.Replacement);
        var output = session.Apply(results).Subtitle!.Paragraphs!;
        Assert.Equal(examples.Select(example => example.Corrected), output.Select(paragraph => paragraph.Text));
    }

    [KiwiFact]
    public void KeepsAmbiguousEndingsWhileCorrectingDependentNounSpacing()
    {
        string[] originals =
        [
            "이 책을 빌려서\n오래 읽을 수 있는데?",
            "책을 읽는데 시간이 걸린다.",
            "갈 수 있는데가 어디야?",
            "그럴 수 있는데 왜 안 해?",
        ];
        string[] expected =
        [
            originals[0],
            "책을 읽는 데 시간이 걸린다.",
            "갈 수 있는 데가 어디야?",
            originals[3],
        ];
        var session = new SpellCheckSession(new PluginRequest
        {
            Subtitle = new PluginSubtitle
            {
                Paragraphs = originals.Select(text => new PluginParagraph { Text = text }).ToList(),
            },
        });

        var response = session.Apply(session.Check(default));
        Assert.Equal(expected, response.Subtitle!.Paragraphs!.Select(paragraph => paragraph.Text));

        var allSuggestions = session.Check(default, excludeAmbiguous: false);
        Assert.Contains(allSuggestions, suggestion => suggestion.Source.ParagraphIndex == 0 && suggestion.Ambiguous);
        var includingAmbiguous = session.Apply(allSuggestions);
        Assert.Equal("이 책을 빌려서\n오래 읽을 수 있는 데?",
            includingAmbiguous.Subtitle!.Paragraphs![0].Text);
    }

    [KiwiFact]
    public void ExpandedDictionaryCorrectsTyposWithoutChangingAmbiguousExpressions()
    {
        (string Original, string Corrected)[] cases =
        [
            ("<i>준비가됀 상태</i>", "<i>준비가된 상태</i>"),
            ("내일이면 끝날 거야. 벌써 다 헀어.", "내일이면 끝날 거야. 벌써 다 했어."),
            ("계획이 돼면 말해 줘.", "계획이 되면 말해 줘."),
            ("그렇게 돼었구나.", "그렇게 되었구나."),
            ("<i>서슴치않고</i>", "<i>서슴지 않고</i>"),
            ("폭팔이 일어났어.", "폭발이 일어났어."),
            ("잠깐 볼께. 먼저 갈께요.", "잠깐 볼게. 먼저 갈게요."),
            ("제가 먼저 먹을께.", "제가 먼저 먹을게."),
            ("어제 그분을 뵜어.", "어제 그분을 뵀어."),
            ("오랜동안 기다렸어.", "오랫동안 기다렸어."),
            ("이건 계약 연애인 거야.", "이건 계약 연애인 거야."),
            ("소설 ‘연애인’을 읽었어.", "소설 ‘연애인’을 읽었어."),
            ("선생님께 됫박을 드릴게.", "선생님께 됫박을 드릴게."),
            ("아, 왠걸 골랐어?", "아, 왠걸 골랐어?"),
            ("벽지를 떈 자국이라 눈을 떌 수 없네.", "벽지를 떈 자국이라 눈을 떌 수 없네."),
            ("그분꺠 인사해.", "그분꺠 인사해."),
            ("진짜아? 오랜 동안 기다렸어.", "진짜아? 오랜 동안 기다렸어."),
        ];

        var session = new SpellCheckSession(new PluginRequest
        {
            Subtitle = new PluginSubtitle
            {
                Paragraphs = cases.Select(item => new PluginParagraph { Text = item.Original }).ToList(),
            },
        });
        var suggestions = session.Check(default, dictionary: CorrectionDictionary.Defaults());
        var dictionaryOnly = suggestions.Where(item => item.Candidate.Reason == SuggestionReason.Dictionary);
        var output = session.Apply(dictionaryOnly).Subtitle!.Paragraphs!;
        Assert.Equal(cases.Select(item => item.Corrected), output.Select(paragraph => paragraph.Text));

        Assert.Single(suggestions, item => item.Source.ParagraphIndex == 4);
        Assert.Contains(suggestions, item => item.Source.ParagraphIndex == 15 &&
            item.Original == "꺠" && item.Candidate.Replacement == "께");
    }

    [KiwiFact]
    public void PreservesReportedEndingsEvenWhenShowingAmbiguousSuggestions()
    {
        (string Original, string Expected)[] examples =
        [
            ("연구실에서 사고가 있었다는데", "연구실에서 사고가 있었다는데"),
            ("연구실에서 사고가 있었다는데 말이야", "연구실에서 사고가 있었다는데 말이야"),
            ("연구실에서 사고가 있었다는데 다음엔 조심해", "연구실에서 사고가 있었다는데 다음엔 조심해"),
            ("연구실에서 사고가 있었다는데\n새 프로트타입이 터졌다는구나, 또다시",
                "연구실에서 사고가 있었다는데\n새 프로토타입이 터졌다는구나, 또다시"),
            ("사고가 있었다는데에서 만났어.", "사고가 있었다는 데에서 만났어."),
            ("사고가 있었다는데가 어디야?", "사고가 있었다는 데가 어디야?"),
        ];
        var session = new SpellCheckSession(new PluginRequest
        {
            Subtitle = new PluginSubtitle
            {
                Paragraphs = examples.Select(example => new PluginParagraph { Text = example.Original }).ToList(),
            },
        });

        var suggestions = session.Check(default, excludeAmbiguous: false);
        var output = session.Apply(suggestions).Subtitle!.Paragraphs!;
        Assert.Equal(examples.Select(example => example.Expected), output.Select(paragraph => paragraph.Text));
    }

    [KiwiFact]
    public void PreservesIntactMorphemesWhileCorrectingVerbSpacing()
    {
        string[] originals =
        [
            "미지의 땅을 빠져나오자,",
            "미지의 땅을 빠져나오자,\n우리가 찾던 것이 보였어.",
            "밥을 먹고갔다.",
            "문을 열고나갔다.",
        ];
        var session = new SpellCheckSession(new PluginRequest
        {
            Subtitle = new PluginSubtitle
            {
                Paragraphs = originals.Select(text => new PluginParagraph { Text = text }).ToList(),
            },
        });

        var suggestions = session.Check(default, excludeAmbiguous: false);
        var output = session.Apply(suggestions).Subtitle!.Paragraphs!;
        Assert.Equal(
            [originals[0], originals[1], "밥을 먹고 갔다.", "문을 열고 나갔다."],
            output.Select(paragraph => paragraph.Text));
    }

    [KiwiFact]
    public void TreatsCloseCompoundVerbAnalysesAsAmbiguous()
    {
        const string original = "여기서 빠져나오면,\n고칠 수 있겠나?";
        var session = new SpellCheckSession(new PluginRequest
        {
            Subtitle = new PluginSubtitle
            {
                Paragraphs = [new PluginParagraph { Text = original }],
            },
        });

        Assert.Empty(session.Check(default));
        var all = session.Check(default, excludeAmbiguous: false);
        Assert.True(Assert.Single(all).Ambiguous);
        Assert.Equal("여기서 빠져 나오면,\n고칠 수 있겠나?", session.Apply(all).Subtitle!.Paragraphs![0].Text);
    }

    [KiwiFact]
    public void KeepsAmbiguousEndingsAcrossSubtitleLines()
    {
        string[] originals =
        [
            "이게 칼날을 막아서\n비모 목숨을 구했어.&#x20;",
            "- 오!\n- 그래픽은 하나도 없는데,",
            "책을 읽는데 시간이 걸린다.",
            "갈 수 있는데가 어디야?",
        ];
        var session = new SpellCheckSession(new PluginRequest
        {
            Subtitle = new PluginSubtitle
            {
                Paragraphs = originals.Select(text => new PluginParagraph { Text = text }).ToList(),
            },
        });

        var response = session.Apply(session.Check(default));
        Assert.Equal(new[] { originals[0], originals[1], "책을 읽는 데 시간이 걸린다.", "갈 수 있는 데가 어디야?" },
            response.Subtitle!.Paragraphs!.Select(paragraph => paragraph.Text));
        var all = session.Check(default, excludeAmbiguous: false);
        Assert.Contains(all, item => item.Source.ParagraphIndex == 0 && item.Ambiguous);
        Assert.Contains(all, item => item.Source.ParagraphIndex == 1 && item.Ambiguous);
    }

    [KiwiFact]
    public void CombinesTypoAndSpacingAtTheSameWordBoundary()
    {
        var session = new SpellCheckSession(new PluginRequest
        {
            Subtitle = new PluginSubtitle
            {
                Paragraphs =
                [
                    new PluginParagraph { Text = "그떄그시절" },
                    new PluginParagraph { Text = "그때그시절" },
                    new PluginParagraph { Text = "😀 <i>그떄그시절</i>" },
                    new PluginParagraph { Text = "그떄 그시절" },
                ],
            },
        });

        var suggestions = session.Check(default);
        var response = session.Apply(suggestions);
        Assert.Equal(new[] { "그때 그 시절", "그때 그 시절", "😀 <i>그때 그 시절</i>", "그때 그 시절" },
            response.Subtitle!.Paragraphs!.Select(paragraph => paragraph.Text));
        Assert.Contains(suggestions, item => item.Source.ParagraphIndex == 0 && item.Candidate.Kind == IssueKind.Spelling);
        Assert.Equal(2, suggestions.Count(item => item.Source.ParagraphIndex == 0 && item.Candidate.Kind == IssueKind.Spacing));
    }

    [KiwiFact]
    public void ProtectsProperNounsAcrossSubtitleWhileKeepingOtherCorrections()
    {
        var session = new SpellCheckSession(new PluginRequest
        {
            Subtitle = new PluginSubtitle
            {
                Paragraphs =
                [
                    new PluginParagraph { Text = "제이크를 찾아올게" },
                    new PluginParagraph { Text = "제이크는 아주 옛날에나 있었어" },
                    new PluginParagraph { Text = "이럿것도" },
                    new PluginParagraph { Text = "오랫만이야!" },
                ],
            },
            SelectedIndices = [1, 2, 3],
        });

        var suggestions = session.Check(default);
        Assert.DoesNotContain(suggestions, item => item.Original == "제이크");
        Assert.Contains(suggestions, item => item.Original == "이럿" && item.Candidate.Replacement == "이런");
        Assert.Contains(suggestions, item => item.Original == "오랫만" && item.Candidate.Replacement == "오랜만");
        Assert.DoesNotContain(suggestions, item => item.Source.ParagraphIndex == 0);
    }

    [KiwiFact]
    public void CorrectsAnEditDistanceTypoWithFuzzyMatching()
    {
        var session = new SpellCheckSession(new PluginRequest
        {
            Subtitle = new PluginSubtitle { Paragraphs = [new PluginParagraph { Text = "이건 정맣 좋은 생각이야" }] },
        });
        var suggestion = Assert.Single(session.Check(default));
        Assert.Equal("정맣", suggestion.Original);
        Assert.Equal("정말", suggestion.Candidate.Replacement);
    }

    [KiwiFact]
    public void ChecksKoreanWithThePinnedNativeLibraryAndModel()
    {
        (string Original, string Expected, string[] Rules)[] fixtures =
        [
            ("그떄 그시절", "그때 그 시절", ["kiwi.basic-typo", "kiwi.spacing"]),
            ("그때 그 시절", "그때 그 시절", []),
            ("다시는안그럴게.", "다시는 안 그럴게.", ["kiwi.spacing", "kiwi.spacing"]),
            ("다시는안 그럴게.", "다시는 안 그럴게.", ["kiwi.spacing"]),
            ("다시는 안그럴게.", "다시는 안 그럴게.", ["kiwi.spacing"]),
            ("다시는 안 그럴게.", "다시는 안 그럴게.", []),
            ("오늘은안갈래.", "오늘은 안 갈래.", ["kiwi.spacing", "kiwi.spacing"]),
            ("핀이 참 안됐다.", "핀이 참 안됐다.", []),
            ("너희는... 딴데보고 있어야해.", "너희는... 딴 데 보고 있어야 해.",
                ["kiwi.spacing", "kiwi.spacing", "kiwi.spacing"]),
            ("너희는... 딴 데 보고 있어야 해.", "너희는... 딴 데 보고 있어야 해.", []),
            ("딴 데보고 있어.", "딴 데 보고 있어.", ["kiwi.spacing"]),
            ("한번 해 보자.", "한번 해 보자.", []),
            ("문을 닫아야한다.", "문을 닫아야 한다.", ["kiwi.spacing"]),
            ("그 아이를 예뻐해.", "그 아이를 예뻐해.", []),
            ("되요. 책를 읽었어", "되요. 책를 읽었어", []),
            ("오랫만이야!", "오랜만이야!", ["kiwi.basic-typo"]),
            ("오랜만이야!", "오랜만이야!", []),
            ("며칠이야?", "며칠이야?", []),
            ("몇일이야?", "몇일이야?", []),
            ("진짜아 고마워!", "진짜아 고마워!", []),
            ("공원에서 릭비랑 만났어.", "공원에서 릭비랑 만났어.", []),
            ("북쪽 숲을 통과하면 도넛 궁전으로 가는길이있습니다.",
                "북쪽 숲을 통과하면 도넛 궁전으로 가는 길이 있습니다.", ["kiwi.spacing", "kiwi.spacing"]),
            ("😀 <i>그떄 그시절</i>\r\n오랫만이야!", "😀 <i>그때 그 시절</i>\r\n오랜만이야!",
                ["kiwi.basic-typo", "kiwi.spacing", "kiwi.basic-typo"]),
            ("<i>그</i>떄", "<i>그</i>떄", []),
            (@"{\i1}그시절{\i0}\N오랫만이야!", @"{\i1}그 시절{\i0}\N오랜만이야!",
                ["kiwi.spacing", "kiwi.basic-typo"]),
            (@"{\p1}m 0 0 l 10 10{\p0}\N오랫만이야!", @"{\p1}m 0 0 l 10 10{\p0}\N오랫만이야!", []),
            ("다 됬어.", "다 됬어.", []),
            ("됐어", "됐어", []),
            ("됐다", "됐다", []),
            ("그시절", "그시절", []), // Outside the selection.
        ];

        var request = new PluginRequest
        {
            Subtitle = new PluginSubtitle
            {
                Paragraphs = fixtures.Select(cue => new PluginParagraph { Text = cue.Original }).ToList(),
            },
            SelectedIndices = Enumerable.Range(0, fixtures.Length - 1).ToList(),
        };

        var session = new SpellCheckSession(request);
        var suggestions = session.Check(default);
        var response = session.Apply(suggestions);
        for (var index = 0; index < fixtures.Length; index++)
        {
            var (original, expected, rules) = fixtures[index];
            Assert.Equal(rules, suggestions.Where(item => item.Source.ParagraphIndex == index)
                .Select(item => item.Candidate.RuleId));
            Assert.Equal(expected, response.Subtitle?.Paragraphs?[index].Text ?? original);
        }
    }

    [KiwiFact]
    public void CorrectsSpacingBeforeDerivedPredicatesWithOrWithoutTypos()
    {
        string[] originals = ["새것처럼멀쩡해.", "새것처럼말쩡해."];
        const string expected = "새것처럼 멀쩡해.";
        var session = new SpellCheckSession(new PluginRequest
        {
            Subtitle = new PluginSubtitle
            {
                Paragraphs = originals.Select(text => new PluginParagraph { Text = text }).ToList(),
            },
        });

        var suggestions = session.Check(default);
        Assert.Equal(
            [IssueKind.Spacing, IssueKind.Spelling, IssueKind.Spacing],
            suggestions.Select(suggestion => suggestion.Candidate.Kind));
        var output = session.Apply(suggestions).Subtitle!.Paragraphs!;
        for (var index = 0; index < originals.Length; index++)
        {
            var cueSuggestions = suggestions.Where(item => item.Source.ParagraphIndex == index).ToArray();
            var row = new SuggestionRow(index, originals[index], cueSuggestions, "SubRip", UiStrings.For("ko"), () => { });
            Assert.Equal(expected, output[index].Text);
            Assert.Equal(expected, row.SuggestedText);
            Assert.Equal(expected, string.Concat(row.Diff.After.Select(part => part.Text)));
        }
    }

    [KiwiFact]
    public void ChecksAllLinesWhenSubtitleEditSendsEmptySelection()
    {
        var session = new SpellCheckSession(new PluginRequest
        {
            SelectedIndices = [],
            Subtitle = new PluginSubtitle
            {
                Paragraphs =
                [
                    new PluginParagraph { Text = "오랫만이야!" },
                    new PluginParagraph { Text = "그시절" },
                    new PluginParagraph { Text = "오랫만이야!", IsComment = true },
                ],
            },
        });

        var suggestions = session.Check(default);
        Assert.Equal(new[] { 0, 1 }, suggestions.Select(item => item.Source.ParagraphIndex));

        var response = session.Apply([suggestions[1]]);
        Assert.Equal(PluginStatus.Ok, response.Status);
        Assert.Equal(new[] { "오랫만이야!", "그 시절", "오랫만이야!" },
            response.Subtitle!.Paragraphs!.Select(paragraph => paragraph.Text));
    }

    [KiwiFact]
    public void FiltersRiskySubtitleBoundariesWhileKeepingReliableCorrections()
    {
        (string Original, string Expected)[] examples =
        [
            ("안좋고말고", "안 좋고말고"),
            ("기쁠 뿐인걸", "기쁠 뿐인걸"),
            ("그냥 다른 게임을 하는게...", "그냥 다른 게임을 하는 게..."),
            ("먹을게요!", "먹을게요!"),
            ("얹혀사는", "얹혀사는"),
            ("있고말고", "있고말고"),
            ("말 그대로 꿰...", "말 그대로 꿰..."),
            ("멋져보이더라.", "멋져 보이더라."),
            ("밥을 먹고갔다.", "밥을 먹고 갔다."),
            ("다시한번 고마워.", "다시 한번 고마워."),
        ];
        var session = new SpellCheckSession(new PluginRequest
        {
            Subtitle = new PluginSubtitle
            {
                Paragraphs = examples.Select(example => new PluginParagraph { Text = example.Original }).ToList(),
            },
        });

        var response = session.Apply(session.Check(default, dictionary: CorrectionDictionary.Defaults()));
        Assert.Equal(examples.Select(example => example.Expected),
            response.Subtitle!.Paragraphs!.Select(paragraph => paragraph.Text));
    }

    [KiwiFact]
    public void CorrectsSpacingInContext()
    {
        // Keep the surrounding language: Kiwi's best analysis can change
        // when the ambiguous expression is tested in isolation.
        (string Original, string ExpectedFragment)[] cases =
        [
            ("저 밖에서 그토록 찾던걸 찾앗을런지", "찾았"),
            ("둘이 탈거야 안탈거야?", "탈 거야 안 탈 거야?"),
            ("통합 포드가 모든 에너지를 흡수하는걸\n막는 방법은 연결을 끊는 것 뿐이야",
                "흡수하는 걸\n막는"),
            ("제이크가 그걸 분해해본다고 했어!", "분해해 본다고"),
            ("<sub>♪ 노래 ♪</sub>\n<i>좁은 방에 갇혀지내는 동안",
                "갇혀 지내는"),
            ("아, 그건 걱장마\n알아서 할테니까", "걱정 마"),
            ("- 그 토치 좀 달라니까\n- 싫어! 내꺼야!", "내 거야"),
            ("분명 어딘가 하자가 있을거에요, 맞죠?", "있을 거예요"),
        ];
        var session = new SpellCheckSession(new PluginRequest
        {
            Subtitle = new PluginSubtitle
            {
                Paragraphs = cases.Select(item => new PluginParagraph { Text = item.Original }).ToList(),
            },
        });

        var suggestions = session.Check(default, dictionary: CorrectionDictionary.Defaults());
        var output = session.Apply(suggestions).Subtitle!.Paragraphs!;
        for (var index = 0; index < cases.Length; index++)
            Assert.Contains(cases[index].ExpectedFragment, output[index].Text);
    }

    [KiwiFact]
    public void SeparatesAuxiliariesAfterLongDerivedPredicates()
    {
        (string Original, string Expected)[] examples =
        [
            ("상자에 비모라고 프린트되어있는데?",
                "상자에 비모라고 프린트되어 있는데?"),
            ("파일이 저장되어있다.", "파일이 저장되어 있다."),
            ("연결돼있다.", "연결돼 있다."),
            ("설명해주다.", "설명해 주다."),
            ("준비해두다.", "준비해 두다."),
            ("그렇게 되어있다.", "그렇게 되어있다."),
            ("직접 해보다.", "직접 해보다."),
            ("그 이유를 궁금해하다.", "그 이유를 궁금해하다."),
        ];
        var session = new SpellCheckSession(new PluginRequest
        {
            Subtitle = new PluginSubtitle
            {
                Paragraphs = examples.Select(example => new PluginParagraph { Text = example.Original }).ToList(),
            },
        });
        var response = session.Apply(session.Check(default));
        Assert.Equal(examples.Select(example => example.Expected),
            response.Subtitle!.Paragraphs!.Select(paragraph => paragraph.Text));
    }

    [KiwiFact]
    public void CorrectsDependentNounSpacingInContext()
    {
        (string Original, string ExpectedFragment)[] cases =
        [
            ("그녀는 아직 경험할게\n많은 어린아이와 같아", "경험할 게\n많은"),
            ("넌 핀에게 속아 영웅이라도 된줄알았고", "된 줄 알았고"),
            ("비모, 트랙터 고치는거좀 도와줄래?", "고치는 거 좀"),
            ("비모랑 있는거좀 방해하지 말아줄래?", "있는 거 좀"),
            ("모디카이, 릭비가 비모한테 고백안할거같아", "할 거 같아"),
        ];
        var session = new SpellCheckSession(new PluginRequest
        {
            Subtitle = new PluginSubtitle
            {
                Paragraphs = cases.Select(item => new PluginParagraph { Text = item.Original }).ToList(),
            },
        });
        var suggestions = session.Check(default);
        var output = session.Apply(suggestions).Subtitle!.Paragraphs!;
        for (var index = 0; index < cases.Length; index++)
            Assert.Contains(cases[index].ExpectedFragment, output[index].Text);
    }

    [KiwiFact]
    public void RegressionsFromFullyUnspacedSubtitleSample()
    {
        (string Original, string Expected)[] cases =
        [
            ("나는그저별일없이살고싶었던것뿐인데", "나는 그저 별일 없이 살고 싶었던 것뿐인데"),
            ("사라지는꿈을꾸곤해", "사라지는 꿈을 꾸곤 해"),
            ("착한건나쁜게아니야", "착한 건 나쁜 게 아니야"),
            // Preserve ambiguous compound nouns and nominal -하다 boundaries.
            ("비디오게임하고싶은사람?", "비디오게임하고 싶은 사람?"),
        ];
        var session = new SpellCheckSession(new PluginRequest
        {
            Subtitle = new PluginSubtitle
            {
                Paragraphs = cases.Select(item => new PluginParagraph { Text = item.Original }).ToList(),
            },
        });

        var suggestions = session.Check(default);
        var output = session.Apply(suggestions).Subtitle!.Paragraphs!;
        Assert.Equal(cases.Select(item => item.Expected), output.Select(paragraph => paragraph.Text));
    }

    [KiwiFact]
    public void ReviewsUncertainWordsWithoutMaskingNearbyCorrections()
    {
        (string Original, string Expected)[] cases =
        [
            ("잠만, 잠만.", "잠만, 잠만."),
            ("그뤠!", "그뤠!"),
            ("안뇽~!", "안뇽~!"),
            ("얌마!", "얌마!"),
            ("<i>지노가 가는거야?</i>", "<i>지노가 가는 거야?</i>"),
            ("웨스트 엔더슨 고등학교", "웨스트 엔더슨 고등학교"),
            ("우린 수년에 걸쳐", "우린 수년에 걸쳐"),
            ("키가 어딨는지 알고 있어요!", "키가 어딨는지 알고 있어요!"),
            ("밥 먹은지 얼마 안 됐어.", "밥 먹은 지 얼마 안 됐어."),
            ("만난지 3년 됐어.", "만난 지 3년 됐어."),
            ("날아가는지 알아?", "날아가는지 알아?"),
            ("전 과확 좋-<i>화산</i> 해요!", "전 과확 좋-<i>화산</i> 해요!"),
            ("연필 로도 써.", "연필로도 써."),
            ("<i>얌마!</i>\n- 학교 에서도 놀아.", "<i>얌마!</i>\n- 학교에서도 놀아."),
            ("그떄 그시절", "그때 그 시절"),
            ("오랫만이야.", "오랜만이야."),
            ("엄뫄, 엄뫄!", "엄뫄, 엄뫄!"),
            ("진쨔!", "진쨔!"),
            ("잘 가, 마이클 젝슨!", "잘 가, 마이클 젝슨!"),
        ];
        var session = new SpellCheckSession(new PluginRequest
        {
            Subtitle = new PluginSubtitle
            {
                Paragraphs = cases.Select(c => new PluginParagraph { Text = c.Original }).ToList(),
            },
        });

        foreach (var dictionary in new[] { new List<DictionaryEntry>(), CorrectionDictionary.Defaults() })
        {
            var output = session.Apply(session.Check(default, dictionary: dictionary)).Subtitle!.Paragraphs!;
            Assert.Equal(cases.Select(c => c.Expected), output.Select(p => p.Text));
        }

        var all = session.Check(default, excludeAmbiguous: false);
        Assert.Contains(all, s => s.Original == "얌마" && s.Ambiguous);
        Assert.Contains(all, s => s.Original == "엔더슨" && s.Ambiguous);
        DictionaryEntry[] custom = [new(DictionaryAction.Replace, "얌마", "야")];
        Assert.Contains(session.Check(default, dictionary: custom),
            s => s.Original == "얌마" && s.Candidate.Replacement == "야" && !s.Ambiguous);
    }

    [KiwiFact]
    public void KeepsANameCorrectionSupportedByAnotherCue()
    {
        var session = new SpellCheckSession(new PluginRequest
        {
            Subtitle = new PluginSubtitle
            {
                Paragraphs = [new PluginParagraph { Text = "마이클 잭슨" },
                    new PluginParagraph { Text = "잘 가, 마이클 젝슨!" }],
            },
            SelectedIndices = [1],
        });

        Assert.Contains(session.Check(default), s => s.Original == "젝슨" && s.Candidate.Replacement == "잭슨");
    }

    private sealed class KiwiFactAttribute : FactAttribute
    {
        public KiwiFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(Kiwi.LibraryVariable)) ||
                string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(Kiwi.ModelVariable)))
            {
                Skip = "Set the local Kiwi library and model paths to run the native integration test.";
            }
        }
    }
}
