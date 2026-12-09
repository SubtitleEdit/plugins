using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using System.Text;
using System.Text.RegularExpressions;
using System.Text.Json;
using SubtitleEdit.Plugins.Shared;
using Icon = Optris.Icons.Avalonia.Icon;

namespace SubtitleEdit.Plugins.KoreanSpellCheck;

public partial class PreviewWindow : Window
{
    private readonly PluginRequest _request;
    private readonly UiStrings _strings;
    private readonly IBrush _beforeHighlight;
    private readonly IBrush _afterHighlight;
    private CancellationTokenSource? _checkCancellation;
    private SpellCheckSession? _session;
    private List<SuggestionRow> _rows = new();
    private List<SuggestionRow>? _allRows;
    private List<SuggestionRow>? _unambiguousRows;
    private readonly Dictionary<int, SuggestionRowState> _rowStates = new();
    private readonly CheckPreferences _preferences;
    private bool _closed;
    private bool _modified;
    private bool _allowClose;
    private WindowPlacement? _normalPlacement;
    private string _sortColumn = "number";
    private bool _sortDescending;
    private string _filter = "all";
    private bool _spacingFirst;

    public PreviewWindow() : this(new PluginRequest()) { }

    internal PreviewWindow(PluginRequest request)
    {
        _request = request;
        _strings = UiStrings.For(request.UiLanguage);
        InitializeComponent();
        _preferences = CheckPreferences.Load();
        ExcludeAmbiguous.Content = _strings.ExcludeAmbiguous;
        ExcludeAmbiguous.IsChecked = _preferences.ExcludeAmbiguous;
        ApplyDictionary.Content = _strings.ApplyDictionary;
        ApplyDictionary.IsChecked = _preferences.ApplyDictionary;
        ExportCsvLabel.Text = _strings.ExportCsv;
        AutomationProperties.SetName(ExportCsv, _strings.ExportCsv);
        ManageDictionaryLabel.Text = _strings.ManageDictionary;
        AutomationProperties.SetName(ManageDictionary, _strings.ManageDictionary);
        var placement = WindowPlacement.Load()?.Fit(Screens.All);
        if (placement is not null)
        {
            MinWidth = Math.Min(MinWidth, placement.Width);
            MinHeight = Math.Min(MinHeight, placement.Height);
            Width = placement.Width;
            Height = placement.Height;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Position = new PixelPoint(placement.X, placement.Y);
        }

        var version = ReadPluginVersion();
        Title = version is null ? _strings.Title : $"{_strings.Title} v{version}";
        Status.Text = _strings.LoadingModel;
        LoadingText.Text = _strings.LoadingModel;
        LanguagePromptTitle.Text = _strings.LanguageWarningTitle;
        LanguagePromptMessage.Text = _strings.LanguageWarningMessage;
        LanguageCancelButton.Content = _strings.Cancel;
        LanguageContinueButton.Content = _strings.Continue;
        CreditPluginBy.Text = _strings.CreditPluginBy;
        AuthorLink.Content = UiStrings.PluginAuthor;
        KiwiCreditText.Text = _strings.Format(UiStrings.KiwiCreditFormat, Kiwi.Version);
        KiwiLicenseLink.Content = UiStrings.KiwiLicense;
        KiwiLicenseLink.NavigateUri = new Uri($"https://github.com/bab2min/Kiwi/blob/v{Kiwi.Version}/LICENSE");
        UpdateSortHeadings();
        EditHint.Text = _strings.EditHint;
        CancelButton.Content = _strings.Cancel;
        DiscardPromptMessage.Text = _strings.DiscardChangesPrompt;
        KeepEditingButton.Content = _strings.Cancel;
        DiscardButton.Content = _strings.Close;
        Apply.Content = _strings.ApplySelected;
        EmptyTitle.Text = _strings.NoSuggestionsTitle;
        EmptyDescription.Text = _strings.NoSuggestionsDescription;
        AutomationProperties.SetName(SelectAll, _strings.SelectAll);
        AutomationProperties.SetName(Results, _strings.Suggestions);

        var dark = PluginApp.ResolveThemeVariant(request) == ThemeVariant.Dark;
        var theme = request.ThemeColors;
        var background = ThemeColor(theme?.BackgroundColor, dark ? "#212121" : "#FFFFFF");
        var accent = ThemeColor(theme?.AccentColor, "#4C6EF5");
        var lightness = (background.R + background.G + background.B) / 3;
        Background = new SolidColorBrush(dark ? background : Shift(background, -12));
        Resources["ReviewSurface"] = new SolidColorBrush(dark ? Shift(background, -3) : background);
        Resources["ReviewHeader"] = new SolidColorBrush(ThemeColor(theme?.BackgroundColorHeader, dark ? "#303030" : "#ECECEC"));
        Resources["ReviewBorder"] = new SolidColorBrush(Shift(background, dark ? 17 : -33));
        Resources["ReviewFieldBorder"] = new SolidColorBrush(Shift(background, dark ? 24 : -51));
        Resources["ReviewButtonBar"] = new SolidColorBrush(Shift(background, dark ? 2 : -17));
        Resources["ReviewButton"] = new SolidColorBrush(Shift(background, dark ? 12 : -5));
        Resources["ReviewHover"] = new SolidColorBrush(Shift(background, dark ? 21 : -29));
        Resources["ReviewAccent"] = new SolidColorBrush(accent);
        Resources["ReviewAccentSoft"] = new SolidColorBrush(Color.FromArgb((byte)(dark ? 70 : 46), accent.R, accent.G, accent.B));
        Resources["ReviewAccentHover"] = new SolidColorBrush(Shift(accent, 14));
        Resources["ReviewOnAccent"] = new SolidColorBrush(ContrastOnAccent(accent));
        Resources["ReviewRowHover"] = new SolidColorBrush(Blend(background, accent, dark ? 0.32 : 0.12));
        var checkFill = Blend(accent, dark ? Colors.White : Colors.Black, dark ? 0.25 : 0.13);
        Resources["ReviewCheckFill"] = new SolidColorBrush(checkFill);
        Resources["ReviewCheckMark"] = new SolidColorBrush(ContrastOnAccent(checkFill));
        Resources["ReviewCheckBorder"] = new SolidColorBrush(Blend(background, dark ? Colors.White : Colors.Black, 0.57));
        Resources["ReviewCheckHoverBorder"] = new SolidColorBrush(
            dark ? Blend(checkFill, Colors.White, 0.48) : Blend(checkFill, Colors.Black, 0.30));
        Resources["ReviewSelected"] = new SolidColorBrush(Blend(background, accent, dark ? 0.6 : 0.23));
        Resources["ReviewMuted"] = new SolidColorBrush(Gray(lightness + (dark ? 122 : -157)));
        Resources["ReviewLink"] = new SolidColorBrush(Color.Parse(dark ? "#83B8F4" : "#2869A8"));
        Resources["SpellingChipForeground"] = new SolidColorBrush(Color.Parse(dark ? "#E8B04C" : "#8A5A00"));
        Resources["SpacingChipForeground"] = new SolidColorBrush(Color.Parse(dark ? "#5FC6D8" : "#006B7D"));
        Resources["SpellingChipBackground"] = new SolidColorBrush(Color.FromArgb(0x20, 0xE8, 0xB0, 0x4C));
        Resources["SpacingChipBackground"] = new SolidColorBrush(Color.FromArgb(0x20, 0x5F, 0xC6, 0xD8));
        Resources["DictionaryChipForeground"] = new SolidColorBrush(Color.Parse(dark ? "#D0B1FF" : "#634499"));
        Resources["DictionaryChipBackground"] = new SolidColorBrush(Color.FromArgb(0x20, 0xAF, 0x82, 0xE7));
        _beforeHighlight = new SolidColorBrush(Color.Parse(dark ? "#663B3D" : "#FFDEDD"));
        _afterHighlight = new SolidColorBrush(Color.Parse(dark ? "#2D5A43" : "#D6F1DB"));

        Results.ItemTemplate = new FuncDataTemplate<SuggestionRow>((row, _) => row is null ? null : BuildRow(row));
        Results.SelectionChanged += (_, _) => UpdateReasons();
    }

    private static string? ReadPluginVersion()
    {
        try
        {
            using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "plugin.json")));
            return manifest.RootElement.TryGetProperty("version", out var version) && version.ValueKind == JsonValueKind.String
                && !string.IsNullOrWhiteSpace(version.GetString()) ? version.GetString() : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    protected override async void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        RememberNormalPlacement();
        PositionChanged += (_, _) => RememberNormalPlacement();
        SizeChanged += (_, _) => RememberNormalPlacement();
        this.BringToForeground();
        try
        {
            _session = new SpellCheckSession(_request, _strings);
            if (_session.SelectedCount == 0)
            {
                Status.Text = _strings.NoSubtitlesStatus;
                EmptyTitle.Text = _strings.NoSubtitlesTitle;
                EmptyDescription.Text = _strings.NoSubtitlesDescription;
                EmptyState.IsVisible = true;
                return;
            }

            if (_session.HasNonKoreanTextOnly())
            {
                MainContent.IsEnabled = false;
                CancelButton.IsCancel = false;
                LanguagePrompt.IsVisible = true;
                LanguageCancelButton.IsCancel = true;
                LanguageContinueButton.IsDefault = true;
                LanguageContinueButton.Focus();
                return;
            }

            await RunCheckAsync();
        }
        catch (Exception exception)
        {
            if (!_closed)
            {
                ShowCheckError(exception);
            }
        }
    }

    private async void OnContinueLanguage(object? sender, RoutedEventArgs e)
    {
        LanguageContinueButton.IsDefault = false;
        LanguageCancelButton.IsCancel = false;
        LanguagePrompt.IsVisible = false;
        MainContent.IsEnabled = true;
        CancelButton.IsCancel = true;
        try
        {
            await RunCheckAsync();
        }
        catch (Exception exception)
        {
            if (!_closed)
            {
                ShowCheckError(exception);
            }
        }
    }

    private async Task RunCheckAsync()
    {
        if (_closed || _checkCancellation is not null || _session is not { } session)
        {
            return;
        }

        using var cancellation = new CancellationTokenSource();
        _checkCancellation = cancellation;
        try
        {
            ResultsToolbar.IsEnabled = false;
            Review.IsEnabled = false;
            Apply.IsEnabled = false;
            if (!session.HasAnalysis)
            {
                Status.Text = _strings.LoadingModel;
                Review.IsVisible = false;
                EmptyState.IsVisible = false;
                LoadingState.IsVisible = true;
                EditHint.IsVisible = true;
            }
            var dictionary = _preferences.ApplyDictionary ? CorrectionDictionary.Load(_strings) : null;
            var suggestions = await Task.Run(() => session.Check(cancellation.Token, excludeAmbiguous: false, dictionary: dictionary), cancellation.Token);
            if (_closed)
            {
                return;
            }

            var paragraphs = _request.Subtitle.Paragraphs!;
            SuggestionRow CreateRow(int index, Suggestion[] items)
            {
                if (!_rowStates.TryGetValue(index, out var state))
                    _rowStates[index] = state = new SuggestionRowState();
                return new SuggestionRow(index, paragraphs[index].Text, items, _request.Subtitle.Format,
                    _strings, OnRowSelectionChanged, state);
            }

            _allRows = suggestions.GroupBy(item => item.Source.ParagraphIndex)
                .Select(group => CreateRow(group.Key, group.OrderBy(item => item.Source.Range.Start).ToArray()))
                .ToList();
            var present = _allRows.Select(row => row.ParagraphIndex).ToHashSet();
            foreach (var (index, state) in _rowStates.Where(item => item.Value.EditedText is not null && !present.Contains(item.Key)).ToArray())
                _allRows.Add(CreateRow(index, []));
            _unambiguousRows = _allRows.Select(row =>
                {
                    var safe = row.Suggestions.Where(item => !item.Ambiguous).ToArray();
                    return safe.Length == row.Suggestions.Count ? row : safe.Length == 0 && row.EditedText is null ? null :
                        CreateRow(row.ParagraphIndex, safe);
                }).OfType<SuggestionRow>().ToList();
            LoadingState.IsVisible = false;
            ExcludeAmbiguous.IsEnabled = true;
            StatusBar.IsVisible = false;
            ResultsToolbar.IsVisible = true;
            ShowSuggestions();
        }
        catch (OperationCanceledException) when (_closed)
        {
        }
        catch (Exception exception)
        {
            if (!_closed)
            {
                ShowCheckError(exception);
            }
        }
        finally
        {
            _checkCancellation = null;
            ResultsToolbar.IsEnabled = true;
            Review.IsEnabled = true;
        }
    }

    private void OnExcludeAmbiguous(object? sender, RoutedEventArgs e)
    {
        _preferences.ExcludeAmbiguous = ExcludeAmbiguous.IsChecked == true;
        _preferences.Save();
        ShowSuggestions();
    }

    private async void OnExportCsv(object? sender, RoutedEventArgs e)
    {
        if (_allRows is null)
        {
            return;
        }

        try
        {
            var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = _strings.ExportCsvTitle,
                SuggestedFileName = "korean-spell-check.csv",
                DefaultExtension = "csv",
                FileTypeChoices =
                [
                    new FilePickerFileType(UiStrings.CsvFileType)
                    {
                        Patterns = ["*.csv"],
                        MimeTypes = ["text/csv"],
                    },
                ],
            });
            if (file is null)
            {
                return;
            }

            await using var stream = await file.OpenWriteAsync();
            await using var writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
            SuggestionCsv.Write(writer, _allRows, _rows, _preferences.ExcludeAmbiguous, _filter, _strings);
            await writer.FlushAsync();
            StatusBar.IsVisible = false;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            Status.Text = _strings.Format(_strings.CsvExportFailedFormat, exception.Message);
            StatusBar.IsVisible = true;
        }
    }

    private async void OnApplyDictionary(object? sender, RoutedEventArgs e)
    {
        var enabled = ApplyDictionary.IsChecked == true;
        _preferences.ApplyDictionary = enabled;
        _preferences.Save();
        await RunCheckAsync();
    }

    private async void OnManageDictionary(object? sender, RoutedEventArgs e)
    {
        await OpenDictionary();
    }

    private Task AddDictionaryExclusion(string target)
    {
        return OpenDictionary(target);
    }

    private async Task OpenDictionary(string? exclusionTarget = null)
    {
        try
        {
            var defaults = CorrectionDictionary.Defaults(_strings);
            var window = new DictionaryWindow(_strings, defaults, CorrectionDictionary.LoadSettings(defaults, _strings), this, exclusionTarget);
            if (await window.ShowDialog<bool>(this) && _preferences.ApplyDictionary)
            {
                await RunCheckAsync();
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException or InvalidDataException or ArgumentException)
        {
            ShowCheckError(exception);
        }
    }

    private void ShowSuggestions()
    {
        if (_allRows is null || _unambiguousRows is null || _session is null) return;
        _rows = _preferences.ExcludeAmbiguous ? _unambiguousRows : _allRows;
        _spacingFirst = SuggestionRow.SpacingFirst(_rows);
        Status.Text = _rows.Count == 0
            ? _strings.Format(_strings.NoSuggestionsSummaryFormat, _session.SelectedCount)
            : string.Empty;
        ResultsSummary.Text = _strings.Format(_strings.ResultsSummaryFormat, _session.SelectedCount, _rows.Count);
        Review.IsVisible = _rows.Count > 0;
        EditHint.IsVisible = Review.IsVisible;
        EmptyState.IsVisible = _rows.Count == 0;
        UpdateFilterButtons();
        RefreshResults();
        UpdateSelection();
    }

    private void ShowCheckError(Exception exception)
    {
        Status.Text = exception.Message;
        StatusBar.IsVisible = true;
        ResultsToolbar.IsVisible = false;
        LoadingState.IsVisible = false;
        Review.IsVisible = false;
        EditHint.IsVisible = false;
        EmptyTitle.Text = _strings.ErrorTitle;
        EmptyDescription.Text = exception.Message;
        EmptyState.IsVisible = true;
    }

    protected override void OnClosed(EventArgs e)
    {
        _closed = true;
        _checkCancellation?.Cancel();
        _normalPlacement?.Save();
        base.OnClosed(e);
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        if (!_allowClose && _modified)
        {
            e.Cancel = true;
            MainContent.IsEnabled = false;
            CancelButton.IsCancel = false;
            Apply.IsDefault = false;
            DiscardPromptMessage.Text = _strings.DiscardChangesPrompt;
            KeepEditingButton.Content = _strings.Cancel;
            DiscardButton.Content = _strings.Close;
            DiscardPrompt.IsVisible = true;
            KeepEditingButton.IsCancel = true;
            KeepEditingButton.IsDefault = true;
            KeepEditingButton.Focus();
        }
        base.OnClosing(e);
    }

    private void OnKeepEditing(object? sender, RoutedEventArgs e)
    {
        KeepEditingButton.IsCancel = false;
        KeepEditingButton.IsDefault = false;
        DiscardPrompt.IsVisible = false;
        MainContent.IsEnabled = true;
        CancelButton.IsCancel = true;
        Apply.IsDefault = true;
    }

    private void OnDiscard(object? sender, RoutedEventArgs e)
    {
        _allowClose = true;
        Close();
    }

    private void RememberNormalPlacement()
    {
        if (WindowState == WindowState.Normal && ClientSize.Width > 0 && ClientSize.Height > 0)
        {
            _normalPlacement = new WindowPlacement(Position.X, Position.Y, ClientSize.Width, ClientSize.Height);
        }
    }

    private Border BuildRow(SuggestionRow row)
    {
        var check = new CheckBox
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        check.Classes.Add("review-check");
        AutomationProperties.SetName(check, _strings.Format(_strings.ApplyRowAutomationFormat, row.Cue));
        check.Bind(CheckBox.IsCheckedProperty, new Binding(nameof(SuggestionRow.Checked))
        {
            Source = row,
            Mode = BindingMode.TwoWay,
        });

        var grid = new Grid { MinHeight = 48 };
        foreach (var headerColumn in HeaderGrid.ColumnDefinitions)
        {
            var column = new ColumnDefinition();
            column.Bind(ColumnDefinition.WidthProperty, new Binding(nameof(ColumnDefinition.Width)) { Source = headerColumn });
            grid.ColumnDefinitions.Add(column);
        }
        grid.Children.Add(check);
        AddCell(new TextBlock
        {
            Text = row.Cue,
            Foreground = (IBrush)Resources["ReviewMuted"]!,
        }, 1);

        var kind = new WrapPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 4, 0, 4) };
        var categories = _spacingFirst
            ? new[] { "spacing", "spelling", "dictionary", "other" }
            : new[] { "spelling", "spacing", "dictionary", "other" };
        foreach (var category in categories)
        {
            if (!row.MatchesFilter(category)) continue;
            kind.Children.Add(category switch
            {
                "spelling" => MakeKindChip(_strings.SpellingKind, "mdi-spellcheck", "Spelling"),
                "spacing" => MakeKindChip(_strings.SpacingKind, "mdi-keyboard-space", "Spacing"),
                "dictionary" => MakeKindChip(_strings.DictionaryKind, "mdi-book-open-variant", "Dictionary"),
                _ => MakeKindChip(_strings.OtherKind, "mdi-pencil", "Spacing"),
            });
        }
        Grid.SetColumn(kind, 2);
        grid.Children.Add(kind);
        var beforePreview = BuildDiffCell(row.CurrentDiff.Before, _beforeHighlight);
        AddCell(beforePreview, 3);
        var afterPreview = BuildDiffCell(row.CurrentDiff.After, _afterHighlight);
        afterPreview.Margin = new Thickness(10, 8);
        afterPreview.FontSize = 13;
        afterPreview.VerticalAlignment = VerticalAlignment.Top;
        var afterCell = new Border { Background = Brushes.Transparent, Child = afterPreview };
        Grid.SetColumn(afterCell, 4);
        grid.Children.Add(afterCell);
        var afterEditArea = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            IsVisible = false,
        };
        var afterEditor = new TextBox
        {
            Text = row.EditorText,
            AcceptsReturn = false,
            TextWrapping = TextWrapping.Wrap,
            MinHeight = 48,
            Margin = new Thickness(10, 6, 4, 6),
            Padding = new Thickness(6, 4),
            FontSize = 13,
            VerticalAlignment = VerticalAlignment.Top,
            Background = (IBrush)Resources["ReviewSurface"]!,
            BorderBrush = (IBrush)Resources["ReviewBorder"]!,
            BorderThickness = new Thickness(1),
        };
        var commitEdit = new Button
        {
            Content = "✓",
            Width = 30,
            Height = 30,
            MinWidth = 30,
            MinHeight = 30,
            Margin = new Thickness(0, 6, 10, 6),
            Padding = new Thickness(0),
            CornerRadius = new CornerRadius(4),
            Background = (IBrush)Resources["ReviewHeader"]!,
            BorderBrush = (IBrush)Resources["ReviewBorder"]!,
            BorderThickness = new Thickness(1),
            Foreground = (IBrush)Resources["ReviewLink"]!,
            VerticalAlignment = VerticalAlignment.Top,
        };
        AutomationProperties.SetName(afterEditor, _strings.Format(_strings.EditRowAutomationFormat, row.Cue));
        AutomationProperties.SetName(commitEdit, _strings.Format(_strings.CommitRowAutomationFormat, row.Cue));
        afterEditor.TextChanged += (_, _) =>
        {
            var text = afterEditor.Text ?? string.Empty;
            if (text != row.EditorText) { _modified = true; }
            row.SetEditedText(text);
        };
        afterCell.DoubleTapped += (_, _) => BeginEdit();

        void BeginEdit()
        {
            afterCell.IsVisible = false;
            afterEditArea.IsVisible = true;
            afterEditor.Focus();
            afterEditor.CaretIndex = afterEditor.Text?.Length ?? 0;
        }
        afterEditor.KeyDown += (_, args) =>
        {
            if (args.Key == Key.Enter)
            {
                args.Handled = true;
                if ((args.KeyModifiers & KeyModifiers.Shift) == 0)
                {
                    CommitEdit();
                }
                else
                {
                    var selectionStart = afterEditor.SelectionStart;
                    var selectionLength = afterEditor.SelectionEnd - selectionStart;
                    afterEditor.Text = (afterEditor.Text ?? string.Empty)
                        .Remove(selectionStart, selectionLength)
                        .Insert(selectionStart, "\n");
                    afterEditor.CaretIndex = selectionStart + 1;
                }
            }
        };
        commitEdit.Click += (_, _) => CommitEdit();
        afterEditArea.Children.Add(afterEditor);
        Grid.SetColumn(commitEdit, 1);
        afterEditArea.Children.Add(commitEdit);
        Grid.SetColumn(afterEditArea, 4);
        grid.Children.Add(afterEditArea);

        void CommitEdit()
        {
            row.SetEditedText(afterEditor.Text ?? string.Empty);
            var diff = row.CurrentDiff;
            SetDiffCell(beforePreview, diff.Before, _beforeHighlight);
            SetDiffCell(afterPreview, diff.After, _afterHighlight);
            afterEditArea.IsVisible = false;
            afterCell.IsVisible = true;
            if (ReferenceEquals(Results.SelectedItem, row))
                UpdateReasons();
        }

        var menu = new ContextMenu { Theme = (ControlTheme?)Resources["ReviewContextMenuTheme"] };
        var editItem = CreateReviewMenuItem("mdi-pencil-outline", _strings.EditSuggestedText);
        editItem.Click += (_, _) => Dispatcher.UIThread.Post(BeginEdit);
        menu.Items.Add(editItem);
        foreach (var target in row.Suggestions.Select(suggestion => suggestion.ExclusionTarget).OfType<string>().Distinct())
        {
            var excludeItem = CreateReviewMenuItem("mdi-book-plus-outline",
                _strings.Format(_strings.AddDictionaryExclusionFormat, target));
            excludeItem.Click += async (_, _) => await AddDictionaryExclusion(target);
            menu.Items.Add(excludeItem);
        }
        menu.Opening += (_, _) => Results.SelectedItem = row;

        return new Border
        {
            Background = Brushes.Transparent,
            BorderBrush = (IBrush)Resources["ReviewBorder"]!,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Child = grid,
            ContextMenu = menu,
        };

        void AddCell(TextBlock cell, int column)
        {
            cell.Margin = new Thickness(10, 8);
            cell.FontSize = 13;
            cell.VerticalAlignment = column > 2 ? VerticalAlignment.Top : VerticalAlignment.Center;
            Grid.SetColumn(cell, column);
            grid.Children.Add(cell);
        }
    }

    private MenuItem CreateReviewMenuItem(string icon, string label)
    {
        var header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        header.Children.Add(new Icon { Value = icon, FontSize = 16, VerticalAlignment = VerticalAlignment.Center });
        header.Children.Add(new TextBlock
        {
            Text = label, FontSize = 13, MaxWidth = 315, TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
        });
        var item = new MenuItem { Header = header, Theme = (ControlTheme?)Resources["ReviewContextItemTheme"] };
        AutomationProperties.SetName(item, label);
        return item;
    }

    private void UpdateReasons()
    {
        ReasonContent.Children.Clear();
        if (Results.SelectedItem is not SuggestionRow row)
        {
            ReasonPanel.IsVisible = false;
            return;
        }

        ReasonPanel.IsVisible = true;
        var heading = _strings.ReasonHeading + (row.EditedText is null ? string.Empty : $" · {_strings.OriginalSuggestionsNote}");
        ReasonContent.Children.Add(new TextBlock { Text = heading, FontWeight = FontWeight.SemiBold, FontSize = 12 });
        foreach (var suggestion in row.Suggestions)
        {
            var candidate = suggestion.Candidate;
            var label = candidate.Kind != IssueKind.Spacing || candidate.Reason == SuggestionReason.Dictionary
                ? $"{suggestion.Original} → {candidate.Replacement}"
                : candidate.Context ?? _strings.SpacingKind;
            ReasonContent.Children.Add(new TextBlock
            {
                Text = $"{label}  ·  {(candidate.Reason == SuggestionReason.Dictionary ? (string.IsNullOrWhiteSpace(candidate.CustomReason) ? _strings.DictionaryReason : candidate.CustomReason) : _strings.Reason(candidate.Reason))}",
                Foreground = (IBrush)Resources["ReviewMuted"]!,
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
            });
        }
    }

    private Border MakeKindChip(string label, string icon, string palette)
    {
        var foreground = (IBrush)Resources[palette + "ChipForeground"]!;
        var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5 };
        content.Children.Add(new Icon { Value = icon, FontSize = 13, Foreground = foreground, VerticalAlignment = VerticalAlignment.Center });
        content.Children.Add(new TextBlock { Text = label, FontSize = 12, Foreground = foreground, VerticalAlignment = VerticalAlignment.Center });
        return new Border
        {
            Background = (IBrush)Resources[palette + "ChipBackground"]!,
            CornerRadius = new CornerRadius(5),
            Padding = new Thickness(7, 2),
            Margin = new Thickness(0, 2, 5, 2),
            Child = content,
        };
    }

    private static TextBlock BuildDiffCell(IReadOnlyList<DiffPart> parts, IBrush highlight)
    {
        var text = new TextBlock { TextWrapping = TextWrapping.Wrap };
        SetDiffCell(text, parts, highlight);
        return text;
    }

    private static void SetDiffCell(TextBlock text, IReadOnlyList<DiffPart> parts, IBrush highlight)
    {
        text.Inlines!.Clear();
        foreach (var part in parts)
        {
            text.Inlines!.Add(new Run(part.Text) { Background = part.Changed ? highlight : null });
        }
    }

    private static Color ThemeColor(string? value, string fallback) =>
        Color.TryParse(value, out var color) && color.A > 0 ? color : Color.Parse(fallback);

    // Same per-channel surface offsets as Subtitle Edit's EditorChrome palette.
    private static Color Shift(Color color, int amount) => Color.FromRgb(
        (byte)Math.Clamp(color.R + amount, 0, 255),
        (byte)Math.Clamp(color.G + amount, 0, 255),
        (byte)Math.Clamp(color.B + amount, 0, 255));

    private static Color Gray(int value)
    {
        var channel = (byte)Math.Clamp(value, 0, 255);
        return Color.FromRgb(channel, channel, channel);
    }

    private static Color ContrastOnAccent(Color color)
    {
        static double Linear(byte value)
        {
            var channel = value / 255.0;
            return channel <= 0.04045 ? channel / 12.92 : Math.Pow((channel + 0.055) / 1.055, 2.4);
        }

        var luminance = 0.2126 * Linear(color.R) + 0.7152 * Linear(color.G) + 0.0722 * Linear(color.B);
        return 1.05 / (luminance + 0.05) >= 3 ? Colors.White : Colors.Black;
    }

    private static Color Blend(Color from, Color to, double amount) => Color.FromRgb(
        (byte)Math.Round(from.R + (to.R - from.R) * amount),
        (byte)Math.Round(from.G + (to.G - from.G) * amount),
        (byte)Math.Round(from.B + (to.B - from.B) * amount));

    private void UpdateSelection()
    {
        var count = _rows.Count(row => row.Checked);
        CheckedCount.Text = _rows.Count == 0 ? string.Empty : _strings.Format(_strings.ApplyCountFormat, count);
        Apply.IsEnabled = count > 0;
        SelectAll.IsEnabled = _rows.Count > 0;
        SelectAll.IsChecked = count == 0 ? false : count == _rows.Count ? true : null;
    }

    private void OnRowSelectionChanged()
    {
        _modified = true;
        UpdateSelection();
    }

    private void OnSortColumn(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string column })
            return;

        _sortDescending = _sortColumn == column && !_sortDescending;
        _sortColumn = column;
        RefreshResults();
        UpdateSortHeadings();
    }

    private void OnFilter(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string filter } || _filter == filter)
            return;

        _filter = filter;
        UpdateFilterButtons();
        RefreshResults();
    }

    private void RefreshResults() => Results.ItemsSource = SuggestionRow.Sort(
        _rows.Where(row => row.MatchesFilter(_filter)), _sortColumn, _sortDescending);

    private void UpdateFilterButtons()
    {
        var first = _spacingFirst ? FilterSpacing : FilterSpelling;
        if (FilterBar.Children[1] != first)
        {
            FilterBar.Children.Remove(first);
            FilterBar.Children.Insert(1, first);
        }
        var dictionaryCount = _rows.Count(row => row.MatchesFilter("dictionary"));
        FilterDictionary.IsVisible = dictionaryCount > 0;
        if (!FilterDictionary.IsVisible && _filter == "dictionary") _filter = "all";
        SetFilterButton(FilterAll, "all", _strings.FilterAll, null, null, _rows.Count);
        SetFilterButton(FilterSpelling, "spelling", _strings.SpellingKind, "mdi-spellcheck", "Spelling", _rows.Count(row => row.MatchesFilter("spelling")));
        SetFilterButton(FilterSpacing, "spacing", _strings.SpacingKind, "mdi-keyboard-space", "Spacing", _rows.Count(row => row.MatchesFilter("spacing")));
        SetFilterButton(FilterDictionary, "dictionary", _strings.DictionaryKind, "mdi-book-open-variant", "Dictionary", dictionaryCount);
    }

    private void SetFilterButton(Button button, string filter, string label, string? icon, string? palette, int count)
    {
        button.Classes.Set("active", _filter == filter);
        var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5 };
        if (icon is not null && palette is not null)
        {
            content.Children.Add(new Icon
            {
                Value = icon, FontSize = 13, Foreground = (IBrush)Resources[palette + "ChipForeground"]!,
                VerticalAlignment = VerticalAlignment.Center,
            });
        }
        content.Children.Add(new TextBlock { Text = $"{label} {count}", VerticalAlignment = VerticalAlignment.Center });
        button.Content = content;
        AutomationProperties.SetName(button, $"{label} {count}");
    }

    private void UpdateSortHeadings()
    {
        string Label(string name, string column) => name + (_sortColumn == column ? (_sortDescending ? " ▼" : " ▲") : "");
        ColumnNumber.Content = Label("#", "number");
        ColumnKind.Content = Label(_strings.ColumnKind, "kind");
        ColumnOriginal.Content = Label(_strings.ColumnOriginal, "original");
        ColumnSuggestion.Content = Label(_strings.ColumnSuggestion, "suggestion");
    }

    private void OnSelectAll(object? sender, RoutedEventArgs e)
    {
        var isChecked = _rows.Any(row => !row.Checked);
        foreach (var row in _rows)
        {
            row.Checked = isChecked;
        }
    }

    private void OnApply(object? sender, RoutedEventArgs e)
    {
        if (_session is not null)
        {
            var selectedRows = _rows.Where(row => row.Checked).ToList();
            var editedParagraphs = selectedRows.Where(row => row.EditedText is not null)
                .ToDictionary(row => row.ParagraphIndex, row => row.EditedText!);
            PluginApp.Response = _session.Apply(
                selectedRows.SelectMany(row => row.Suggestions),
                editedParagraphs);
            _allowClose = true;
            Close();
        }
    }

    private void OnCancel(object? sender, RoutedEventArgs e) => Close();
}

internal sealed class SuggestionRowState
{
    internal bool Checked { get; set; } = true;
    internal string? EditedText { get; set; }
}

internal sealed class SuggestionRow(
    int cueIndex,
    string original,
    Suggestion[] suggestions,
    string subtitleFormat,
    UiStrings strings,
    Action selectionChanged,
    SuggestionRowState? state = null)
    : ObservableObject
{
    private static readonly Regex SubtitleLineBreakPattern = new(
        @"\r\n|[\r\n]|\\[Nn]|<br\s*/?\s*>",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private readonly string _lineBreakToken = GetLineBreakToken(original, subtitleFormat);
    private readonly SuggestionRowState _state = state ?? new();

    internal IReadOnlyList<Suggestion> Suggestions { get; } = suggestions;
    internal CueDiff Diff { get; } = CueDiff.Create(original, suggestions);
    internal CueDiff CurrentDiff => EditedText is null || EditedText == SuggestedText ? Diff : CueDiff.Compare(original, EditedText);
    internal string Cue => (cueIndex + 1).ToString();
    internal int ParagraphIndex => cueIndex;
    internal string OriginalText => original;
    internal string SuggestedText { get; } = ApplySuggestions(original, suggestions, strings);
    internal string EditorText => SubtitleLineBreakPattern.Replace(EditedText ?? SuggestedText, "\n");
    internal string? EditedText => _state.EditedText;

    internal string Kind => suggestions.Length == 0 ? strings.OtherKind : string.Join(", ", suggestions.Select(item => Category(item.Candidate)).Distinct()
        .Select(category => category switch
        {
            "spelling" => strings.SpellingKind,
            "spacing" => strings.SpacingKind,
            "dictionary" => strings.DictionaryKind,
            _ => strings.OtherKind,
        }));

    internal bool MatchesFilter(string filter) =>
        filter == "all" || suggestions.Length == 0 && filter == "other" || suggestions.Any(item => Category(item.Candidate) == filter);

    private static string Category(Candidate candidate) => candidate.Kind switch
    {
        IssueKind.Spelling => "spelling",
        IssueKind.Spacing => "spacing",
        IssueKind.Other when candidate.Reason == SuggestionReason.Dictionary => "dictionary",
        _ => "other",
    };

    internal static bool SpacingFirst(IReadOnlyCollection<SuggestionRow> rows) =>
        rows.Count(row => row.MatchesFilter("spacing")) > rows.Count(row => row.MatchesFilter("spelling"));

    internal static List<SuggestionRow> Sort(IEnumerable<SuggestionRow> rows, string column, bool descending)
    {
        var comparer = StringComparer.CurrentCultureIgnoreCase;
        return column switch
        {
            "kind" => (descending ? rows.OrderByDescending(row => row.Kind, comparer) : rows.OrderBy(row => row.Kind, comparer)).ThenBy(row => row.ParagraphIndex).ToList(),
            "original" => (descending ? rows.OrderByDescending(row => row.OriginalText, comparer) : rows.OrderBy(row => row.OriginalText, comparer)).ThenBy(row => row.ParagraphIndex).ToList(),
            "suggestion" => (descending ? rows.OrderByDescending(row => row.EditedText ?? row.SuggestedText, comparer) : rows.OrderBy(row => row.EditedText ?? row.SuggestedText, comparer)).ThenBy(row => row.ParagraphIndex).ToList(),
            _ => (descending ? rows.OrderByDescending(row => row.ParagraphIndex) : rows.OrderBy(row => row.ParagraphIndex)).ToList(),
        };
    }

    public bool Checked
    {
        get => _state.Checked;
        set
        {
            if (_state.Checked != value)
            {
                _state.Checked = value;
                OnPropertyChanged();
                selectionChanged();
            }
        }
    }

    internal void SetEditedText(string editorText)
    {
        var normalized = editorText.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        _state.EditedText = normalized == SubtitleLineBreakPattern.Replace(SuggestedText, "\n")
            ? null : normalized.Replace("\n", _lineBreakToken, StringComparison.Ordinal);
    }

    private static string ApplySuggestions(string original, IReadOnlyList<Suggestion> suggestions, UiStrings strings)
    {
        foreach (var suggestion in suggestions.OrderByDescending(item => item.Source.Range.Start)
                     .ThenByDescending(item => item.Source.Range.Length))
        {
            var range = suggestion.Source.Range;
            if (range.Start < 0 || range.Length < 0 || range.End > original.Length)
            {
                throw new InvalidDataException(strings.InvalidSuggestionRange);
            }

            original = original.Remove(range.Start, range.Length).Insert(range.Start, suggestion.Candidate.Replacement);
        }

        return original;
    }

    private static string GetLineBreakToken(string original, string subtitleFormat)
    {
        var match = SubtitleLineBreakPattern.Match(original);
        if (match.Success)
        {
            return match.Value;
        }

        return subtitleFormat.Contains("Sub Station Alpha", StringComparison.OrdinalIgnoreCase)
            ? @"\N"
            : Environment.NewLine;
    }
}
