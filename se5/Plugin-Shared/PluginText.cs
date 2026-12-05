using System.Reflection;
using System.Text.Json;

namespace SubtitleEdit.Plugins.Shared;

public sealed class PluginText
{
    private static PluginText _current = new([], []);
    private readonly Dictionary<string, string> _english;
    private readonly Dictionary<string, string> _translation;

    private PluginText(Dictionary<string, string> english, Dictionary<string, string> translation)
    {
        _english = english;
        _translation = translation;
    }

    // Each plugin runs in a separate process with a single request.
    public static void Initialize(Assembly assembly, string? uiLanguage)
    {
        _current = Load(assembly, uiLanguage);
    }

    public static PluginText Load(Assembly assembly, string? uiLanguage)
    {
        var english = Read(assembly, "English");
        var language = uiLanguage?.Trim();
        if (string.IsNullOrEmpty(language) || language.Equals("English", StringComparison.OrdinalIgnoreCase))
        {
            return new PluginText(english, []);
        }

        return new PluginText(english, Read(assembly, language));
    }

    public static string Get(string key, string? fallback = null) => _current.Lookup(key, fallback);

    public static string Format(string key, string fallback, params object?[] args)
    {
        try
        {
            return string.Format(Get(key, fallback), args);
        }
        catch (FormatException)
        {
            return string.Format(fallback, args);
        }
    }

    public string Lookup(string key, string? fallback = null)
    {
        if (_translation.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value))
        {
            return value;
        }

        return _english.TryGetValue(key, out value) && !string.IsNullOrWhiteSpace(value) ? value : fallback ?? key;
    }

    private static Dictionary<string, string> Read(Assembly assembly, string language)
    {
        var resource = assembly.GetManifestResourceNames().FirstOrDefault(name =>
            name.Equals($"Localization.{language}.json", StringComparison.OrdinalIgnoreCase));
        if (resource == null)
        {
            return [];
        }

        try
        {
            using var stream = assembly.GetManifestResourceStream(resource);
            return stream == null ? [] : JsonSerializer.Deserialize<Dictionary<string, string>>(stream) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
