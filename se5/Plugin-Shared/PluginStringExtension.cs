namespace SubtitleEdit.Plugins.Shared;

/// <summary>Looks up a text key in the current plugin's embedded localization resources.</summary>
public sealed class PluginStringExtension(string key)
{
    public string ProvideValue() => PluginText.Get(key);
}
