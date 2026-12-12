using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using AuroraAssetEditorLinux.Classes;

namespace AuroraAssetEditorLinux;

public partial class App : Application
{
    internal static AuroraAssetEditorLinux.Classes.FtpOperations FtpOperations { get; } = new();

    public override void Initialize()
    {
        Localization.Initialize();
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = new MainWindow();
        }

        base.OnFrameworkInitializationCompleted();
    }
}
