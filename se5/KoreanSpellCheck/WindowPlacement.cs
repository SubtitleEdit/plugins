using System.Text.Json;
using Avalonia;
using Avalonia.Platform;

namespace SubtitleEdit.Plugins.KoreanSpellCheck;

internal sealed record WindowPlacement(int X, int Y, double Width, double Height)
{
    private static string SettingsPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Subtitle Edit", "KoreanSpellCheck", "window.json");

    internal static WindowPlacement? Load()
    {
        try
        {
            if (string.IsNullOrEmpty(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)))
                return null;
            return JsonSerializer.Deserialize<WindowPlacement>(File.ReadAllText(SettingsPath));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
        {
            return null;
        }
    }

    internal void Save()
    {
        try
        {
            if (string.IsNullOrEmpty(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)))
                return;
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
            File.WriteAllText(SettingsPath, JsonSerializer.Serialize(this));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            // Window preferences must not interfere with applying subtitle changes.
        }
    }

    internal WindowPlacement? Fit(IReadOnlyList<Screen> screens) =>
        Fit(screens.Select(s => new ScreenArea(s.WorkingArea, s.Scaling, s.IsPrimary)).ToList());

    internal WindowPlacement? Fit(IReadOnlyList<ScreenArea> screens)
    {
        if (!double.IsFinite(Width) || !double.IsFinite(Height) || Width <= 0 || Height <= 0 || screens.Count == 0)
            return null;

        var screen = screens.FirstOrDefault(s => X >= s.WorkingArea.X && X < s.WorkingArea.Right &&
                                                  Y >= s.WorkingArea.Y && Y < s.WorkingArea.Bottom)
                     ?? screens.FirstOrDefault(s => s.IsPrimary) ?? screens[0];
        var area = screen.WorkingArea;
        var scale = screen.Scaling;
        if (area.Width <= 0 || area.Height <= 0 || !double.IsFinite(scale) || scale <= 0)
            return null;

        var width = Math.Min(Math.Max(Width, 720), area.Width / scale);
        var height = Math.Min(Math.Max(Height, 420), area.Height / scale);
        var pixelWidth = Math.Min(area.Width, (int)Math.Ceiling(width * scale));
        var pixelHeight = Math.Min(area.Height, (int)Math.Ceiling(height * scale));
        var x = Math.Clamp((long)X, (long)area.X, (long)area.Right - pixelWidth);
        var y = Math.Clamp((long)Y, (long)area.Y, (long)area.Bottom - pixelHeight);
        return new WindowPlacement((int)x, (int)y, width, height);
    }
}

internal sealed record ScreenArea(PixelRect WorkingArea, double Scaling, bool IsPrimary);

internal sealed class CheckPreferences
{
    public bool ExcludeAmbiguous { get; set; } = true;
    public bool ApplyDictionary { get; set; } = true;

    private static string SettingsPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Subtitle Edit", "KoreanSpellCheck", "preferences.json");

    internal static CheckPreferences Load()
    {
        try
        {
            if (string.IsNullOrEmpty(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)))
                return new();
            return JsonSerializer.Deserialize<CheckPreferences>(File.ReadAllText(SettingsPath)) ?? new();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
        {
            return new();
        }
    }

    internal void Save()
    {
        try
        {
            if (string.IsNullOrEmpty(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)))
                return;
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
            File.WriteAllText(SettingsPath, JsonSerializer.Serialize(this));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            // Preferences must not interfere with applying subtitle changes.
        }
    }
}
