using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Themes.Fluent;
using EveOPreview.Mac.Models;
using EveOPreview.Mac.Services;
using EveOPreview.Mac.ViewModels;
using EveOPreview.Mac.Views;

AppBuilder.Configure<PreviewApp>().UsePlatformDetect().StartWithClassicDesktopLifetime(args);

public sealed class PreviewApp : Application
{
    private MenuBarController? _menu;
    public override void Initialize() { Name = "EVE-O Design Preview"; Styles.Add(new FluentTheme()); }
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var model = new MainWindowViewModel(new ExampleWindows(), new ExampleSettings(), new NoOverlays());
            const string previewStatus = "Design preview: example clients only, no game capture.";
            model.Status = previewStatus;
            model.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(model.Status) && model.Status != previewStatus) model.Status = previewStatus;
            };
            var window = new MainWindow { DataContext = model, Title = "EVE-O Design Preview" };
            desktop.MainWindow = window;
            _menu = new MenuBarController(window, model, () =>
            {
                _menu?.WindowController.PrepareToExit();
                desktop.Shutdown();
            });
            desktop.ShutdownMode = _menu.WindowController.IsAvailable ? ShutdownMode.OnExplicitShutdown : ShutdownMode.OnMainWindowClose;
            desktop.Exit += (_, _) => _menu?.Dispose();
            if (TryGetFeature(typeof(IActivatableLifetime)) is IActivatableLifetime activation)
                activation.Activated += (_, e) => { if (e.Kind == ActivationKind.Reopen) _menu?.WindowController.Show(); };
        }
        base.OnFrameworkInitializationCompleted();
    }
}

sealed class ExampleWindows : IMacWindowService
{
    public string? PreviewPermissionError => null;
    public Task<IReadOnlyList<ClientWindowInfo>> GetWindowsAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<ClientWindowInfo>>([
            new() { ProcessName = "exefile", WindowTitle = "EVE - SihKic", WindowId = 1001, ProcessId = 1 },
            new() { ProcessName = "exefile", WindowTitle = "EVE - Scout", WindowId = 1002, ProcessId = 2 }
        ]);
    public Task ActivateWindowAsync(ClientWindowInfo window, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public NativeWindowCapture CreateWindowPreview(int windowId, PixelSize size) => throw new InvalidOperationException("Design preview never captures windows");
}
sealed class ExampleSettings : IAppSettingsStore
{
    private AppSettings _settings = new() { CheckUpdatesOnStartup = false, PreviewsAlwaysOnTop = true, ShowFrames = true, HighlightActiveClient = true, ZoomOnHover = true };
    public Task<AppSettings> LoadAsync(CancellationToken cancellationToken = default) => Task.FromResult(_settings);
    public Task UpdateAsync(Func<AppSettings, AppSettings> update, CancellationToken cancellationToken = default)
    {
        _settings = update(_settings);
        return Task.CompletedTask;
    }
}
sealed class NoOverlays : IOverlayWindowManager
{
    public void SyncOverlays(IReadOnlyList<ClientWindowInfo> clients, AppSettings settings, Func<ClientWindowInfo, Task> activateClientAsync) { }
    public void Dispose() { }
}
