using System.Text.Json;
using System.Text.Json.Serialization;

namespace SubtitleEdit.Plugins.KoreanSpellCheck;

internal enum DictionaryAction { Exclude, Replace }
internal sealed record DictionaryEntry(DictionaryAction Action, string Target, string Replacement = "",
    IssueKind Kind = IssueKind.Spelling, string Reason = "", bool Enabled = true, bool MatchInsideWord = false)
{
    internal DictionaryKey Key => new(Action, Target);
}

internal sealed record DictionaryKey(DictionaryAction Action, string Target);
internal sealed record DictionarySettings(List<DictionaryEntry> Custom, HashSet<DictionaryKey> DisabledDefaults);

internal static class CorrectionDictionary
{
    private static readonly DictionaryEntry LegacyPastTense = new(DictionaryAction.Replace, "됬어", "됐어",
        Reason: "‘되었어’가 줄어든 ‘됐어’가 올바른 표기입니다.");
    private static readonly DictionaryKey PastTenseKey = new(DictionaryAction.Replace, "됬");

    internal static string SettingsPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Subtitle Edit", "KoreanSpellCheck", "dictionary.json");

    internal static List<DictionaryEntry> Defaults(UiStrings? strings = null)
    {
        using var stream = typeof(CorrectionDictionary).Assembly.GetManifestResourceStream("KoreanSpellCheck.default-dictionary.json")
            ?? throw new InvalidDataException((strings ?? UiStrings.For(null)).MissingDefaultDictionary);
        var options = new JsonSerializerOptions();
        options.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false));
        return JsonSerializer.Deserialize<List<DictionaryEntry>>(stream, options)
            ?? throw new InvalidDataException((strings ?? UiStrings.For(null)).InvalidDefaultDictionary);
    }

    internal static List<DictionaryEntry> Load(UiStrings strings)
    {
        var defaults = Defaults(strings);
        var settings = LoadSettings(defaults, strings);
        return EnabledEntries(defaults, settings);
    }

    internal static List<DictionaryEntry> EnabledEntries(IReadOnlyList<DictionaryEntry> defaults, DictionarySettings settings)
    {
        var customKeys = settings.Custom.Select(entry => entry.Key).ToHashSet();
        return settings.Custom.Where(entry => entry.Enabled).Concat(defaults.Where(entry =>
            !customKeys.Contains(entry.Key) && !settings.DisabledDefaults.Contains(entry.Key))).ToList();
    }

    internal static DictionarySettings LoadSettings(IReadOnlyList<DictionaryEntry> defaults, UiStrings strings)
    {
        if (!File.Exists(SettingsPath)) return new([], []);
        using var document = JsonDocument.Parse(File.ReadAllText(SettingsPath));
        return ReadSettings(document.RootElement, defaults, strings);
    }

    internal static DictionarySettings ReadSettings(JsonElement root, IReadOnlyList<DictionaryEntry> defaults, UiStrings? strings = null)
    {
        DictionarySettings? settings;
        if (root.ValueKind == JsonValueKind.Array)
        {
            var legacy = root.Deserialize<List<DictionaryEntry>>()!;
            // Only these presets were ever saved in the old combined list.
            DictionaryKey[] oldPresets =
            [
                new(DictionaryAction.Replace, "몇일"),
                new(DictionaryAction.Replace, "되요"),
                LegacyPastTense.Key,
            ];
            var legacyKeys = legacy.Select(entry => entry.Key).ToHashSet();
            settings = new(legacy.Where(entry => entry != LegacyPastTense &&
                (!oldPresets.Contains(entry.Key) || !defaults.Contains(entry))).ToList(),
                oldPresets.Where(key => !legacyKeys.Contains(key)).ToHashSet());
        }

        else
        {
            settings = root.Deserialize<DictionarySettings>();
        }

        if (settings is not { Custom: not null, DisabledDefaults: not null })
            throw new InvalidDataException((strings ?? UiStrings.For(null)).InvalidDictionary);
        if (settings.DisabledDefaults.Remove(LegacyPastTense.Key))
            settings.DisabledDefaults.Add(PastTenseKey);
        return settings;
    }

    private sealed record CustomDictionaryFile(int Version, List<DictionaryEntry> Entries);

    private static readonly JsonSerializerOptions TransferOptions = new()
    {
        WriteIndented = true,
        IgnoreReadOnlyProperties = true,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.Create(
            System.Text.Unicode.UnicodeRanges.BasicLatin, System.Text.Unicode.UnicodeRanges.HangulSyllables),
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) },
    };

    internal static Task ExportCustomAsync(Stream stream, List<DictionaryEntry> custom) =>
        JsonSerializer.SerializeAsync(stream, new CustomDictionaryFile(1, custom), TransferOptions);

    internal static async Task<List<DictionaryEntry>> ReadCustomAsync(Stream stream)
    {
        var file = await JsonSerializer.DeserializeAsync<CustomDictionaryFile>(stream, TransferOptions);
        if (file is not { Version: 1 } || file.Entries.Any(entry => entry is null ||
            !Enum.IsDefined(entry.Action) || !Enum.IsDefined(entry.Kind) || !ValidExpressions(entry)))
            throw new InvalidDataException();
        return file.Entries;
    }

    internal static bool ValidExpressions(DictionaryEntry entry) =>
        !string.IsNullOrWhiteSpace(entry.Target) && entry.Target == entry.Target.Trim() &&
        entry.Target.IndexOfAny(['\r', '\n']) < 0 && entry.Replacement.IndexOfAny(['\r', '\n']) < 0 &&
        (entry.Action != DictionaryAction.Replace || (!string.IsNullOrWhiteSpace(entry.Replacement) &&
            entry.Replacement == entry.Replacement.Trim() && entry.Target != entry.Replacement));

    internal static int MergeCustom(List<DictionaryEntry> custom, IEnumerable<DictionaryEntry> imported)
    {
        var keys = custom.Select(entry => entry.Key).ToHashSet();
        var previousCount = custom.Count;
        custom.AddRange(imported.Where(entry => keys.Add(entry.Key)));
        return custom.Count - previousCount;
    }

    internal static void Save(DictionarySettings settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
        var temp = SettingsPath + ".tmp";
        try
        {
            File.WriteAllText(temp, JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(temp, SettingsPath, true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    internal static List<Candidate> Apply(string text, IReadOnlyList<Morpheme> tokens,
        IEnumerable<Candidate> existing, IReadOnlyList<DictionaryEntry> entries)
    {
        var excluded = entries.Where(e => e.Action == DictionaryAction.Exclude && !string.IsNullOrEmpty(e.Target))
            .SelectMany(e => Matches(text, e.Target).Select(start => new TextRange(start, e.Target.Length))).ToList();
        // An inserted space at either edge belongs to the neighbouring word, not the expression.
        bool Blocked(TextRange r) => excluded.Any(x => r.Length == 0
            ? r.Start > x.Start && r.Start < x.End : r.Start < x.End && x.Start < r.End);
        var added = new List<Candidate>();
        foreach (var entry in entries.Where(e => e.Action == DictionaryAction.Replace &&
                     !string.IsNullOrEmpty(e.Target) && !string.IsNullOrEmpty(e.Replacement)))
        {
            foreach (var start in Matches(text, entry.Target))
            {
                var range = new TextRange(start, entry.Target.Length);
                if (!entry.MatchInsideWord)
                {
                    // Allow an analyzed particle or ending after the expression.
                    if (start > 0 && char.IsLetterOrDigit(text[start - 1])) continue;
                    if (range.End < text.Length && char.IsLetterOrDigit(text[range.End]) &&
                        !tokens.Any(t => t.Start == range.End && (t.Tag.StartsWith('J') || t.Tag.StartsWith('E') || t.Tag == "VCP"))) continue;
                }
                if (Blocked(range) || added.Any(c => c.Range.ConflictsWith(range))) continue;
                added.Add(new Candidate("dictionary.replace", entry.Kind, range, entry.Replacement,
                    SuggestionReason.Dictionary, null, entry.Reason));
            }
        }
        return added.Concat(existing.Where(c => !Blocked(c.Range) && !added.Any(a => a.Range.ConflictsWith(c.Range)))).ToList();
    }

    private static IEnumerable<int> Matches(string text, string target)
    {
        for (var index = 0; index <= text.Length - target.Length;)
        {
            var found = text.IndexOf(target, index, StringComparison.Ordinal);
            if (found < 0) yield break;
            yield return found;
            index = found + 1;
        }
    }
}
