using Avalonia;
using Avalonia.Controls;
using Avalonia.Automation;
using Avalonia.Input;
using Optris.Icons.Avalonia;
using Avalonia.Controls.Templates;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using System.Text.Json;

namespace SubtitleEdit.Plugins.KoreanSpellCheck;

public partial class DictionaryWindow : Window
{
    private readonly UiStrings _strings;
    private readonly IReadOnlyList<DictionaryEntry> _defaults;
    private readonly List<DictionaryEntry> _entries;
    private readonly DictionarySettings _original;
    private readonly HashSet<DictionaryKey> _disabledDefaults;
    private IReadOnlyList<DictionaryEntry> VisibleEntries => _showDefaults ? _defaults : _entries;
    private bool _showDefaults = true;
    private bool _refreshing;
    private bool _allowClose;
    private DictionaryAction _action = DictionaryAction.Replace;
    private IssueKind _kind = IssueKind.Spelling;
    private int _editing = -1;

    public DictionaryWindow() : this(UiStrings.For("ko"), [], new([], []), null) { }
    internal DictionaryWindow(UiStrings strings, IReadOnlyList<DictionaryEntry> defaults, DictionarySettings settings, PreviewWindow? owner,
        string? exclusionTarget = null)
    {
        _strings = strings;
        _defaults = defaults;
        _original = settings;
        _entries = [.. settings.Custom];
        _disabledDefaults = [.. settings.DisabledDefaults];
        InitializeComponent();
        if (owner is not null)
        {
            Background = owner.Background;
            foreach (var key in new[] { "ReviewSurface", "ReviewBorder", "ReviewFieldBorder", "ReviewButton", "ReviewHover", "ReviewAccent", "ReviewAccentSoft", "ReviewOnAccent", "ReviewSelected", "ReviewMuted", "ReviewRowHover",
                "ReviewCheckBorder", "ReviewCheckHoverBorder", "ReviewCheckFill", "ReviewCheckMark" })
                Resources[key] = owner.Resources[key];
        }
        Title = _strings.DictionaryKind;
        DefaultsTab.Content = _strings.BuiltInDictionary;
        CustomTab.Content = _strings.CustomDictionary;
        ImportButton.Content = _strings.Import;
        ExportButton.Content = _strings.Export;
        SetIconButton(NewButton, "mdi-plus", _strings.NewEntry);
        ActionLabel.Text = _strings.ActionLabel;
        ExcludeButton.Content = _strings.Exclude;
        ReplaceButton.Content = _strings.Replace;
        TargetLabel.Text = _strings.Expression;
        ReplacementLabel.Text = _strings.Replacement;
        KindLabel.Text = _strings.CorrectionType;
        SpellingButton.Content = strings.SpellingKind;
        SpacingButton.Content = strings.SpacingKind;
        OtherButton.Content = strings.OtherKind;
        ReasonLabel.Text = _strings.OptionalReason;
        SaveEntryButton.Content = _strings.SaveEntry;
        CancelButton.Content = strings.Cancel;
        DoneButton.Content = _strings.Save;
        DiscardMessage.Text = _strings.DiscardDictionaryPrompt;
        KeepEditingButton.Content = strings.Cancel;
        DiscardButton.Content = _strings.DiscardChanges;
        Entries.ItemTemplate = new FuncDataTemplate<DictionaryEntry>((entry, _) => entry is null ? null : BuildEntry(entry));
        if (exclusionTarget is null)
            Refresh(_defaults.Count > 0 ? 0 : -1);
        else
        {
            _showDefaults = false;
            Refresh();
            _action = DictionaryAction.Exclude;
            Target.Text = exclusionTarget;
            UpdateButtons();
            Opened += (_, _) =>
            {
                Target.Focus();
                Target.CaretIndex = Target.Text?.Length ?? 0;
            };
        }
    }

    private static void SetIconButton(Button button, string icon, string label)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        panel.Children.Add(new Icon { Value = icon, FontSize = 16, VerticalAlignment = VerticalAlignment.Center });
        panel.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center });
        button.Content = panel;
        AutomationProperties.SetName(button, label);
    }

    private Control BuildEntry(DictionaryEntry entry)
    {
        var isDefault = _showDefaults;
        var label = entry.Action == DictionaryAction.Exclude ? entry.Target : $"{entry.Target} → {entry.Replacement}";
        var check = new CheckBox
        {
            IsChecked = isDefault ? !_disabledDefaults.Contains(entry.Key) : entry.Enabled,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(5, 0, 0, 0),
        };
        check.Classes.Add("review-check");
        AutomationProperties.SetName(check, label);
        check.Click += (_, _) =>
        {
            var enabled = check.IsChecked == true;
            if (isDefault)
            {
                if (enabled) _disabledDefaults.Remove(entry.Key);
                else _disabledDefaults.Add(entry.Key);
            }
            else
            {
                var index = _entries.FindIndex(item => item.Key == entry.Key);
                if (index >= 0) _entries[index] = _entries[index] with { Enabled = enabled };
            }
            UpdateButtons();
        };

        var panel = new StackPanel { Margin = new Thickness(5, 9, 12, 9), Spacing = 3 };
        panel.Children.Add(new TextBlock { Text = label, TextTrimming = TextTrimming.CharacterEllipsis, FontWeight = FontWeight.SemiBold });
        panel.Children.Add(new TextBlock
        {
            Text = entry.Action == DictionaryAction.Exclude ? _strings.Exclude : $"{_strings.Replace} · {KindName(entry.Kind)}",
            FontSize = 12,
            Foreground = (IBrush?)Resources["ReviewMuted"],
        });
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
        Grid.SetColumn(panel, 1);
        row.Children.Add(check);
        row.Children.Add(panel);
        if (!isDefault)
        {
            var delete = new Button
            {
                Content = new Icon { Value = "mdi-delete-outline", FontSize = 16 },
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 5, 0),
            };
            delete.Classes.Add("row-delete");
            var deleteLabel = _strings.Format(_strings.DeleteEntryFormat, label);
            AutomationProperties.SetName(delete, deleteLabel);
            ToolTip.SetTip(delete, _strings.Delete);
            delete.Click += (_, _) => DeleteEntry(entry);
            Grid.SetColumn(delete, 2);
            row.Children.Add(delete);
        }
        return new Border { BorderBrush = (IBrush?)Resources["ReviewBorder"], BorderThickness = new Thickness(0, 0, 0, 1), Child = row };
    }

    private string KindName(IssueKind kind) => kind switch { IssueKind.Spelling => _strings.SpellingKind, IssueKind.Spacing => _strings.SpacingKind, _ => _strings.OtherKind };
    private void Refresh(int selected = -1)
    {
        _refreshing = true;
        Entries.ItemsSource = VisibleEntries.ToArray();
        Entries.SelectedIndex = selected;
        _refreshing = false;
        LoadEditor(selected);
    }

    private void LoadEditor(int index)
    {
        _editing = index;
        var entry = index >= 0 ? VisibleEntries[index] : new DictionaryEntry(DictionaryAction.Replace, "");
        Target.Text = entry.Target;
        Replacement.Text = entry.Replacement;
        Reason.Text = entry.Reason;
        _action = entry.Action;
        _kind = entry.Kind;
        Error.Text = "";
        UpdateButtons();
    }

    private void UpdateButtons()
    {
        DefaultsTab.Classes.Set("active", _showDefaults);
        CustomTab.Classes.Set("active", !_showDefaults);
        CustomActions.IsVisible = !_showDefaults;
        Editor.IsVisible = !_showDefaults || _editing >= 0;
        Editor.IsEnabled = !_showDefaults;
        SaveEntryButton.IsVisible = !_showDefaults;
        UpdateRuleToggle();
        ExcludeButton.Classes.Set("active", _action == DictionaryAction.Exclude);
        ReplaceButton.Classes.Set("active", _action == DictionaryAction.Replace);
        SpellingButton.Classes.Set("active", _kind == IssueKind.Spelling);
        SpacingButton.Classes.Set("active", _kind == IssueKind.Spacing);
        OtherButton.Classes.Set("active", _kind == IssueKind.Other);
        ReplacementFields.IsVisible = _action == DictionaryAction.Replace;
    }

    private void OnSelect(object? sender, SelectionChangedEventArgs e)
    {
        if (_refreshing) return;
        LoadEditor(Entries.SelectedIndex);
    }

    private void OnDefaults(object? s, RoutedEventArgs e) => SwitchTab(true);
    private void OnCustom(object? s, RoutedEventArgs e) => SwitchTab(false);

    private void SwitchTab(bool defaults)
    {
        if (_showDefaults == defaults) return;
        _showDefaults = defaults;
        Refresh(VisibleEntries.Count > 0 ? 0 : -1);
    }

    private void OnNew(object? s, RoutedEventArgs e)
    {
        Refresh();
        Target.Focus();
    }

    private void DeleteEntry(DictionaryEntry entry)
    {
        if (_showDefaults) return;
        var index = _entries.FindIndex(item => item.Key == entry.Key);
        if (index < 0) return;
        var deletingEdited = index == _editing;
        _entries.RemoveAt(index);
        var selected = deletingEdited ? Math.Min(index, _entries.Count - 1) : _editing > index ? _editing - 1 : _editing;
        Refresh(selected);
    }

    private int CheckedRules => _defaults.Count(entry => !_disabledDefaults.Contains(entry.Key)) +
        _entries.Count(entry => entry.Enabled);

    private int TotalRules => _defaults.Count + _entries.Count;

    private void UpdateRuleToggle()
    {
        var checkedRules = CheckedRules;
        var activeRules = CorrectionDictionary.EnabledEntries(_defaults, new(_entries, _disabledDefaults)).Count;
        UseRules.IsEnabled = TotalRules > 0;
        UseRules.IsChecked = checkedRules == 0 ? false : checkedRules == TotalRules ? true : null;
        var label = _strings.RulesInUse(activeRules);
        UseRules.Content = label;
        AutomationProperties.SetName(UseRules, label);
    }

    private void OnToggleRules(object? s, RoutedEventArgs e)
    {
        if (!StageEntry())
        {
            UpdateRuleToggle();
            return;
        }

        var enable = CheckedRules < TotalRules;
        var defaultKeys = _defaults.Select(entry => entry.Key);
        if (enable)
            _disabledDefaults.ExceptWith(defaultKeys);
        else
            _disabledDefaults.UnionWith(defaultKeys);

        for (var i = 0; i < _entries.Count; i++)
            _entries[i] = _entries[i] with { Enabled = enable };
        Refresh(_editing);
    }

    private void OnExclude(object? s, RoutedEventArgs e) { _action = DictionaryAction.Exclude; UpdateButtons(); }
    private void OnReplace(object? s, RoutedEventArgs e) { _action = DictionaryAction.Replace; UpdateButtons(); }
    private void OnSpelling(object? s, RoutedEventArgs e) { _kind = IssueKind.Spelling; UpdateButtons(); }
    private void OnSpacing(object? s, RoutedEventArgs e) { _kind = IssueKind.Spacing; UpdateButtons(); }
    private void OnOther(object? s, RoutedEventArgs e) { _kind = IssueKind.Other; UpdateButtons(); }
    private DictionaryEntry Draft => new(_action, (Target.Text ?? "").Trim(),
        _action == DictionaryAction.Replace ? (Replacement.Text ?? "").Trim() : "",
        _action == DictionaryAction.Replace ? _kind : IssueKind.Spelling,
        _action == DictionaryAction.Replace ? (Reason.Text ?? "").Trim() : "",
        _editing < 0 || _showDefaults || _entries[_editing].Enabled,
        _action == DictionaryAction.Replace && _editing >= 0 && !_showDefaults && _entries[_editing].MatchInsideWord);

    private bool DraftChanged => !_showDefaults && (_editing >= 0
        ? Draft != _entries[_editing]
        : Draft.Target.Length > 0 || Draft.Replacement.Length > 0 || Draft.Reason.Length > 0);

    private bool StageEntry()
    {
        if (!DraftChanged) return true;
        var entry = Draft;
        if (!CorrectionDictionary.ValidExpressions(entry))
        {
            Error.Text = _strings.InvalidExpressions;
            return false;
        }
        if (_entries.Where((_, i) => i != _editing).Any(item => item.Key == entry.Key))
        {
            Error.Text = _strings.DuplicateExpression;
            return false;
        }
        if (_editing >= 0) _entries[_editing] = entry;
        else
        {
            _editing = _entries.Count;
            _entries.Add(entry);
        }
        return true;
    }

    private static readonly FilePickerFileType DictionaryJson = new(UiStrings.JsonFileType)
    {
        Patterns = ["*.json"], MimeTypes = ["application/json"],
    };

    private async void OnImport(object? sender, RoutedEventArgs e)
    {
        MainContent.IsEnabled = false;
        try
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = _strings.ImportDictionaryTitle,
                FileTypeFilter = [DictionaryJson],
            });
            using var file = files.FirstOrDefault();
            if (file is null) return;
            await using var stream = await file.OpenReadAsync();
            var imported = await CorrectionDictionary.ReadCustomAsync(stream);
            if (!IsVisible || !StageEntry()) return;
            var firstNew = _entries.Count;
            var added = CorrectionDictionary.MergeCustom(_entries, imported);
            Refresh(added > 0 ? firstNew : _editing);
            if (added == 0)
                Error.Text = _strings.NoNewEntries;
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException)
        {
            Error.Text = _strings.InvalidDictionaryFile;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            Error.Text = ex.Message;
        }
        finally
        {
            MainContent.IsEnabled = !DiscardPrompt.IsVisible;
        }
    }

    private async void OnExport(object? sender, RoutedEventArgs e)
    {
        if (!StageEntry()) return;
        Refresh(_editing);
        var custom = _entries.ToList();
        try
        {
            using var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = _strings.ExportDictionaryTitle,
                SuggestedFileName = "korean-spell-check-dictionary.json",
                DefaultExtension = "json",
                FileTypeChoices = [DictionaryJson],
            });
            if (file is null) return;
            await using var stream = await file.OpenWriteAsync();
            if (stream.CanSeek) stream.SetLength(0);
            await CorrectionDictionary.ExportCustomAsync(stream, custom);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            Error.Text = ex.Message;
        }
    }

    private void OnSaveEntry(object? s, RoutedEventArgs e)
    {
        if (StageEntry()) Refresh(_editing);
    }

    private bool HasChanges => DraftChanged || !_entries.SequenceEqual(_original.Custom) ||
        !_disabledDefaults.SetEquals(_original.DisabledDefaults);

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        if (!_allowClose && HasChanges)
        {
            e.Cancel = true;
            MainContent.IsEnabled = false;
            DiscardPrompt.IsVisible = true;
            KeepEditingButton.Focus();
        }
        base.OnClosing(e);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || e.Key != Key.Escape) return;
        e.Handled = true;
        if (DiscardPrompt.IsVisible) OnKeepEditing(this, e);
        else Close(false);
    }

    private void OnKeepEditing(object? s, RoutedEventArgs e)
    {
        DiscardPrompt.IsVisible = false;
        MainContent.IsEnabled = true;
        CancelButton.Focus();
    }

    private void OnDiscard(object? s, RoutedEventArgs e)
    {
        _allowClose = true;
        Close(false);
    }

    private void OnCancel(object? s, RoutedEventArgs e) => Close(false);

    private void OnDone(object? s, RoutedEventArgs e)
    {
        if (!HasChanges)
        {
            Close(false);
            return;
        }
        if (!StageEntry()) return;
        try
        {
            CorrectionDictionary.Save(new(_entries, _disabledDefaults));
            _allowClose = true;
            Close(true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            Error.Text = ex.Message;
        }
    }
}
