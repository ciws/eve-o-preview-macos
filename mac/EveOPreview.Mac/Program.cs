using Avalonia;
using System;
using EveOPreview.Mac.Services;

namespace EveOPreview.Mac;

sealed class Program
{
    // Initialization code. Don't use any Avalonia, third-party APIs or any
    // SynchronizationContext-reliant code before AppMain is called: things aren't initialized
    // yet and stuff might break.
    [STAThread]
    public static void Main(string[] args) => BuildAvaloniaApp()
        .StartWithClassicDesktopLifetime(args);

    // Avalonia configuration, don't remove; also used by visual designer.
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            // With "Show thumbnails over full-screen clients" on, start as an accessory
            // app (no Dock icon) so the Dock icon doesn't flash at launch. The setting
            // can also be changed while running (MenuBarMode.Apply).
            .With(new MacOSPlatformOptions { ShowInDock = !MenuBarMode.ReadSavedSetting() })
            .WithInterFont()
            .LogToTrace();
}
