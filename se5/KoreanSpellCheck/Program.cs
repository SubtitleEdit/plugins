using Avalonia.Controls;
using Avalonia.Themes.Fluent;
using Optris.Icons.Avalonia;
using Optris.Icons.Avalonia.MaterialDesign;
using SubtitleEdit.Plugins.Shared;

namespace SubtitleEdit.Plugins.KoreanSpellCheck;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        IconProvider.Current.Register<MaterialDesignIconProvider>();
        return PluginBootstrap.Run<KoreanSpellApp>(args);
    }
}

public sealed class KoreanSpellApp : PluginApp
{
    public override void Initialize() => Styles.Add(new FluentTheme());

    protected override Window CreateMainWindow(PluginRequest request) => new PreviewWindow(request);
}
