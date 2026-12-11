using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.Threading;
using EveOPreview.Mac.Models;
using EveOPreview.Mac.Services;
using EveOPreview.Mac.Views;

var renderDesign = args.Contains("--design");
AppBuilder.Configure<EveOPreview.Mac.App>().UseSkia()
    .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = !renderDesign }).SetupWithoutStarting();
var checks = 0;
void Check(bool condition, string message)
{
    if (!condition) throw new Exception(message);
    checks++;
}
void Invoke(object target, string method, params object[] args) =>
    target.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(target, args);
T Field<T>(object target, string name) => (T)target.GetType()
    .GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(target)!;

var a = new ClientWindowInfo { WindowId = 0, ProcessId = 100, ProcessName = "exefile", WindowTitle = "EVE - A" };
var b = new ClientWindowInfo { WindowId = 0, ProcessId = 200, ProcessName = "exefile", WindowTitle = "EVE - B" };
foreach (var hideActive in new[] { false, true })
foreach (var hideOutside in new[] { false, true })
foreach (var active in new ClientWindowInfo?[] { null, a, b })
foreach (var client in new[] { a, b })
{
    var options = new AppSettings { HidePreviewOfActiveClient = hideActive, HidePreviewsWhenClientNotActive = hideOutside };
    var expected = !(hideOutside && active is null) && !(hideActive && ReferenceEquals(client, active));
    Check(OverlayBehavior.IsVisible(options, client, active) == expected, "Visibility matrix");
}
Check(OverlayBehavior.FindActive([a, b], 200) == b, "Active EVE PID");
Check(OverlayBehavior.FindActive([a, b], 999) is null, "Other app is not EVE");
Check(OverlayBehavior.ZoomScale(10, 320, 200, 640, 480) == 2, "Zoom screen clamp");
Check(OverlayBehavior.ZoomScale(2, 320, 200, 100, 80) == 1, "Small screen does not shrink base size");

var store = new MemoryStore();
var state = new FakeState { FrontmostProcessId = 100 };
using (var manager = new OverlayWindowManager(new FakeWindows(), store, state))
{
    var settings = new AppSettings { BehaviorSettingsVersion = 1, UniqueLayoutForEachClient = true };
    settings.OverlayPositions[a.WindowTitle] = new() { X = 30, Y = 120 };
    settings.OverlayPositions[b.WindowTitle] = new() { X = 30, Y = 330 };
    manager.SyncOverlays([a, b], settings, _ => Task.CompletedTask);
    var windows = Field<Dictionary<string, OverlayThumbnailWindow>>(manager, "_windows");
    var wa = windows[a.WindowTitle];
    var wb = windows[b.WindowTitle];
    Invoke(manager, "OnOverlayPositionChanged", a, new PixelPoint(160, 170));
    Check(settings.ClientLayouts[a.WindowTitle][a.WindowTitle].X == 160, "A layout saves independently");
    Check(store.Settings.ClientLayouts[a.WindowTitle][a.WindowTitle].X == 160, "A layout persisted");
    state.FrontmostProcessId = 200;
    Invoke(manager, "UpdateWindowState");
    Check(wa.Position == new PixelPoint(30, 120), "New B layout starts from shared layout");
    Invoke(manager, "OnOverlayPositionChanged", a, new PixelPoint(260, 270));
    state.FrontmostProcessId = 100;
    Invoke(manager, "UpdateWindowState");
    Check(wa.Position == new PixelPoint(160, 170), "Switch back restores A layout");
    Check(settings.ClientLayouts[b.WindowTitle][a.WindowTitle].X == 260, "B layout kept separate");
    typeof(OverlayThumbnailWindow).GetField("_dragStartPointer", BindingFlags.Instance | BindingFlags.NonPublic)!
        .SetValue(wa, new PixelPoint(1, 1));
    state.FrontmostProcessId = 200;
    Invoke(manager, "UpdateWindowState");
    Check(wa.Position == new PixelPoint(160, 170), "Layout does not move while dragging");
    typeof(OverlayThumbnailWindow).GetField("_dragStartPointer", BindingFlags.Instance | BindingFlags.NonPublic)!
        .SetValue(wa, null);
    Invoke(manager, "UpdateWindowState");
    Check(wa.Position == new PixelPoint(260, 270), "Deferred layout applies after drag");
    state.FrontmostProcessId = 100;
    Invoke(manager, "UpdateWindowState");
    state.FrontmostProcessId = 999;
    Invoke(manager, "UpdateWindowState");
    Check(wa.Position == new PixelPoint(160, 170), "Other apps do not change layout owner");

    settings.HidePreviewOfActiveClient = true;
    state.FrontmostProcessId = 100;
    Invoke(manager, "UpdateWindowState");
    Check(!wa.IsVisible && wb.IsVisible, "Only active preview hidden");
    settings.HidePreviewsWhenClientNotActive = true;
    state.FrontmostProcessId = 999;
    Invoke(manager, "UpdateWindowState");
    Check(!wa.IsVisible && !wb.IsVisible, "All previews hidden outside EVE");
    settings.HidePreviewsWhenClientNotActive = false;
    settings.HidePreviewOfActiveClient = false;
    Invoke(manager, "UpdateWindowState");
    Check(wa.IsVisible && wb.IsVisible, "Options off restore previews");
    Check(!wa.ShowActivated, "Showing overlay cannot steal focus");

    settings.MinimizeInactiveClients = true;
    state.FrontmostProcessId = 100;
    Invoke(manager, "UpdateWindowState");
    Check(state.Minimized.SequenceEqual(new[] { 200 }), "Only inactive EVE minimized");
    Invoke(manager, "UpdateWindowState");
    Check(state.Minimized.Count == 1, "No repeated minimize on every poll");
    state.FrontmostProcessId = 999;
    Invoke(manager, "UpdateWindowState");
    Check(state.Minimized.Count == 1, "No minimization outside EVE");
    settings.MinimizeInactiveClients = false;
    Invoke(manager, "UpdateWindowState");
    state.Allowed = false;
    settings.MinimizeInactiveClients = true;
    state.FrontmostProcessId = 200;
    Invoke(manager, "UpdateWindowState");
    Check(manager.BehaviorError?.Contains("Accessibility") == true, "Permission failure is visible");
    Check(state.Minimized.Count == 1, "No window changes without Accessibility");
    settings.MinimizeInactiveClients = false;
    Invoke(manager, "UpdateWindowState");
    settings.TrackClientLocations = false;
    Invoke(manager, "OnOverlayPositionChanged", a, new PixelPoint(900, 900));
    Check(settings.ClientLayouts[a.WindowTitle][a.WindowTitle].X == 160, "Tracking off does not overwrite saved positions");
    state.Allowed = true;
    state.OnMinimize = () => state.FrontmostProcessId = 999;
    state.FrontmostProcessId = 100;
    settings.MinimizeInactiveClients = true;
    var c = new ClientWindowInfo { WindowId = 0, ProcessId = 300, ProcessName = "exefile", WindowTitle = "EVE - C" };
    manager.SyncOverlays([a, b, c], settings, _ => Task.CompletedTask);
    Check(state.Minimized.Count == 2 && !state.Minimized.Contains(300), "Focus change stops the minimize batch");
    state.OnMinimize = null;

    var zoomSettings = new AppSettings { ZoomOnHover = true, ZoomFactor = 2, ShowFrames = true };
    wa.ApplySettings(zoomSettings);
    wa.Position = new PixelPoint(50, 50);
    var basePosition = wa.Position;
    Invoke(wa, "SetZoom", true);
    Check(wa.Width > zoomSettings.ThumbnailWidth, "Hover zoom enlarges preview");
    wa.ApplySettings(zoomSettings);
    Check(wa.Width > zoomSettings.ThumbnailWidth, "Periodic sync does not collapse zoom");
    Invoke(wa, "SetZoom", false);
    Check(wa.Width == 320 && wa.Height == 200 && wa.Position == basePosition, "Zoom exit restores exact geometry");
    wa.SetActive(true);
    Check(Field<Border>(wa, "_root").BorderThickness.Left == 2, "Active frame highlighted");
    zoomSettings.ShowFrames = false;
    wa.ApplySettings(zoomSettings);
    Check(Field<Border>(wa, "_root").BorderThickness.Left == 0, "Frames can be disabled");
    zoomSettings.ShowFrames = true;
    zoomSettings.HighlightActiveClient = false;
    wa.ApplySettings(zoomSettings);
    Check(Field<Border>(wa, "_root").BorderThickness.Left == 1, "Highlight can be disabled");
    zoomSettings.ShowOverlay = false;
    wa.ApplySettings(zoomSettings);
    Check(!Field<Border>(wa, "_header").IsVisible, "Title visibility remains independent");
}

var pointerWindow = new OverlayThumbnailWindow();
var activations = 0;
var positionSaves = 0;
pointerWindow.BindClient(a, _ => { activations++; return Task.CompletedTask; });
pointerWindow.ApplySettings(new AppSettings { ZoomOnHover = true });
pointerWindow.PositionChangedByUser += (_, _) => positionSaves++;
pointerWindow.Show();
pointerWindow.UpdateLayout();
pointerWindow.MouseMove(new Point(20, 20));
Check(pointerWindow.Width > 320, "Pointer entry triggers hover zoom");
pointerWindow.MouseMove(new Point(-20, -20));
Check(pointerWindow.Width == 320, "Pointer exit cancels hover zoom");
Check(positionSaves == 0, "Hover does not persist temporary geometry");
pointerWindow.MouseDown(new Point(20, 20), MouseButton.Left);
pointerWindow.MouseUp(new Point(20, 20), MouseButton.Left);
Check(activations == 1, "Click activates matching client");
pointerWindow.SetActive(true);
pointerWindow.MouseDown(new Point(20, 20), MouseButton.Left);
pointerWindow.MouseUp(new Point(20, 20), MouseButton.Left);
Check(activations == 1, "Marked active client ignores redundant activation");
pointerWindow.MouseDown(new Point(20, 20), MouseButton.Left);
pointerWindow.MouseMove(new Point(60, 60), RawInputModifiers.LeftMouseButton);
pointerWindow.MouseUp(new Point(60, 60), MouseButton.Left);
Check(positionSaves == 1 && activations == 1, "Drag saves once without activating client");
pointerWindow.Close();

// A frozen frame belongs to the thumbnail, not the disposed native stream.
var frozen = new Avalonia.Media.Imaging.WriteableBitmap(new PixelSize(2, 2), new Vector(96, 96),
    Avalonia.Platform.PixelFormat.Bgra8888, Avalonia.Platform.AlphaFormat.Premul);
var capture = (NativeWindowCapture)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(NativeWindowCapture));
typeof(NativeWindowCapture).GetField("_bitmap", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(capture, frozen);
typeof(NativeWindowCapture).GetField("_sequence", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(capture, 1UL);
Check(ReferenceEquals(capture.DetachLatestFrame(), frozen), "Capture transfers latest bitmap ownership");
Check(capture.DetachLatestFrame() is null, "Bitmap can only be detached once");
capture.Dispose();
using (frozen.Lock()) { Check(true, "Detached bitmap survives capture disposal"); }
frozen.Dispose();

var noFrameWindow = new OverlayThumbnailWindow();
noFrameWindow.SetCapturePaused(true);
Invoke(noFrameWindow, "ApplyPendingPause");
Check(!Field<bool>(noFrameWindow, "_capturePaused"), "Focused preview waits for a frame before pausing");
noFrameWindow.Close();

var backgroundWindow = new Window();
using (var background = new BackgroundWindowController(backgroundWindow) { IsAvailable = true })
{
    backgroundWindow.Show();
    backgroundWindow.Close();
    Check(!backgroundWindow.IsVisible, "Close hides window in background mode");
    background.Show();
    Check(backgroundWindow.IsVisible, "Hidden window can be reopened");
    backgroundWindow.WindowState = WindowState.Minimized;
    Dispatcher.UIThread.RunJobs();
    Check(!backgroundWindow.IsVisible, "Minimize hides window in background mode");
    background.Show();
    Check(backgroundWindow.IsVisible && backgroundWindow.WindowState == WindowState.Normal, "Menu restore resets minimized state");
    backgroundWindow.WindowState = WindowState.Minimized;
    background.Show();
    Dispatcher.UIThread.RunJobs();
    Check(backgroundWindow.IsVisible, "Queued minimize does not rehide restored window");
    background.PrepareToExit();
    var closed = false;
    backgroundWindow.Closed += (_, _) => closed = true;
    backgroundWindow.Close();
    Check(closed, "Explicit quit really closes window");
}
var unsupportedWindow = new Window();
using (var unsupported = new BackgroundWindowController(unsupportedWindow))
{
    var closed = false;
    unsupportedWindow.Closed += (_, _) => closed = true;
    unsupportedWindow.Show();
    unsupportedWindow.Close();
    Check(closed, "No tray support never strands a hidden window");
}

var directory = Path.Combine(Path.GetTempPath(), $"eve-behavior-tests-{Guid.NewGuid():N}");
Task.Run(async () =>
{
try
{
    var disk = new JsonAppSettingsStore(Path.Combine(directory, "settings.json"));
    await disk.UpdateAsync(_ => new AppSettings { MinimizeInactiveClients = true });
    Check(!(await disk.LoadAsync()).MinimizeInactiveClients, "Old placeholder cannot auto-enable minimization");
    await disk.UpdateAsync(_ => new AppSettings
    {
        BehaviorSettingsVersion = 1,
        MinimizeInactiveClients = true,
        ClientLayouts = store.Settings.ClientLayouts
    });
    var restored = await disk.LoadAsync();
    Check(restored.MinimizeInactiveClients, "Explicit minimize preference persists");
    Check(restored.ClientLayouts[a.WindowTitle][a.WindowTitle].X == 160, "Layouts survive JSON round trip");
}
finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
}).GetAwaiter().GetResult();
Console.WriteLine($"PASS: {checks} overlay behavior, layout, zoom, minimization and settings checks.");

if (renderDesign)
{
    var screenshots = Path.Combine(Path.GetTempPath(), "eve-preview-design");
    Directory.CreateDirectory(screenshots);
    var uiStore = new MemoryStore();
    uiStore.Settings.CheckUpdatesOnStartup = false;
    var uiManager = new FakeOverlayManager();
    var vm = new EveOPreview.Mac.ViewModels.MainWindowViewModel(new FakeWindows(), uiStore, uiManager);
    var window = new MainWindow { DataContext = vm };
    window.Show();
    vm.Clients.Add(a);
    vm.Clients.Add(b);
    vm.SelectedClient = a;
    vm.NeedsScreenRecordingPermission = false;
    vm.Status = "Found 2 EVE windows. Live previews are running.";
    vm.UpdateStatus = "No update available";
    var nav = window.FindControl<TabControl>("Navigation")!;
    foreach (var theme in new[] { ThemeVariant.Light, ThemeVariant.Dark })
    foreach (var width in new[] { 740, 500 })
    foreach (var tab in new[] { 0, 1, 2, 3 })
    {
        window.RequestedThemeVariant = theme;
        window.Width = width;
        window.Height = 530;
        nav.SelectedIndex = tab;
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Check(nav.TabStripPlacement == (width < 650 ? Dock.Top : Dock.Left), "Responsive navigation");
        using var frame = window.CaptureRenderedFrame() ?? throw new Exception("UI frame missing");
        frame.Save(Path.Combine(screenshots, $"{theme}-{width}-{tab}.png"));
    }
    vm.Clients.Clear();
    window.Width = 740;
    nav.SelectedIndex = 0;
    window.UpdateLayout();
    using (var frame = window.CaptureRenderedFrame()) frame!.Save(Path.Combine(screenshots, "empty.png"));
    vm.NeedsScreenRecordingPermission = true;
    window.Width = 500;
    window.UpdateLayout();
    using (var frame = window.CaptureRenderedFrame()) frame!.Save(Path.Combine(screenshots, "permission.png"));
    vm.NeedsScreenRecordingPermission = false;
    vm.Clients.Add(a);
    vm.Clients.Add(b);
    vm.SelectedClient = a;
    window.Width = 740;
    vm.IsCheckingUpdate = true;
    vm.UpdateProgress = 56;
    vm.UpdateStatus = "Downloading v0.3.0...";
    Dispatcher.UIThread.RunJobs();
    window.UpdateLayout();
    using (var frame = window.CaptureRenderedFrame()) frame!.Save(Path.Combine(screenshots, "downloading.png"));
    window.Close();
    Console.WriteLine($"PASS: responsive UI render checks. Screenshots: {screenshots}");
}

sealed class MemoryStore : IAppSettingsStore
{
    public AppSettings Settings = new();
    public Task<AppSettings> LoadAsync(CancellationToken cancellationToken = default) => Task.FromResult(Settings);
    public Task UpdateAsync(Func<AppSettings, AppSettings> update, CancellationToken cancellationToken = default)
    {
        Settings = update(Settings);
        return Task.CompletedTask;
    }
}
sealed class FakeState : IClientWindowState
{
    public int FrontmostProcessId { get; set; }
    public bool Allowed = true;
    public List<int> Minimized = new();
    public Action? OnMinimize;
    public bool HasAccessibility() => Allowed;
    public Task<int> MinimizeAsync(ClientWindowInfo client, int expectedForegroundPid)
    {
        if (FrontmostProcessId != expectedForegroundPid) return Task.FromResult(0);
        Minimized.Add(client.ProcessId);
        OnMinimize?.Invoke();
        return Task.FromResult(1);
    }
}
sealed class FakeWindows : IMacWindowService
{
    public string? PreviewPermissionError => null;
    public Task<IReadOnlyList<ClientWindowInfo>> GetWindowsAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<ClientWindowInfo>>([]);
    public Task ActivateWindowAsync(ClientWindowInfo window, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public NativeWindowCapture CreateWindowPreview(int windowId, PixelSize size) => throw new Exception("Tests must not capture real windows");
}

sealed class FakeOverlayManager : IOverlayWindowManager
{
    public void SyncOverlays(IReadOnlyList<ClientWindowInfo> clients, AppSettings settings, Func<ClientWindowInfo, Task> activateClientAsync) { }
    public void Dispose() { }
}
