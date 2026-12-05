using Optris.Icons.Avalonia;
using Optris.Icons.Avalonia.MaterialDesign;
using SubtitleEdit.Plugins.Shared;
using SubtitleEdit.Plugins.FrenchTypography.ViewModels;
using System;

namespace SubtitleEdit.Plugins.FrenchTypography;

public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        IconProvider.Current.Register<MaterialDesignIconProvider>();
        return PluginBootstrap.Run<App>(args, request => new MainViewModel(request).BuildBatchResponse());
    }
}
