using SubtitleEdit.Plugins.FrenchTypography.Logic;
using SubtitleEdit.Plugins.Shared;
using Xunit;

namespace SubtitleEdit.Plugins.FrenchTypography.Tests;

public class PluginTextTests
{
    [Fact]
    public void ReadsLocalizedResourcesUsingTheHostLanguageName()
    {
        var resources = PluginText.Load(typeof(Strings).Assembly, "  japanese  ");

        Assert.Equal("キャンセル", resources.Lookup("Cancel"));
        Assert.Equal("Default text", resources.Lookup("UnknownKey", "Default text"));
    }

    [Fact]
    public void UsesEnglishWhenTheRequestedLanguageIsUnavailable()
    {
        var resources = PluginText.Load(typeof(Strings).Assembly, "Unknown language");

        Assert.Equal("Cancel", resources.Lookup("Cancel"));
    }
}
