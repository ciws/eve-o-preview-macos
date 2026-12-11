using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Threading;
using EveOPreview.Mac.Models;
using EveOPreview.Mac.Views;

namespace EveOPreview.Mac.Services;

public sealed class OverlayWindowManager : IOverlayWindowManager
{
    private readonly IMacWindowService _windowService;
    private readonly IAppSettingsStore _settingsStore;
    private readonly IClientWindowState _windowState;
    private readonly Dictionary<string, OverlayThumbnailWindow> _windows = new();
    private readonly DispatcherTimer _previewTimer;
    private readonly DispatcherTimer _stateTimer;
    private AppSettings _currentSettings = new();
    private IReadOnlyList<ClientWindowInfo> _clients = [];
    private string? _layoutOwner;
    private bool _uniqueLayout;
    private bool _minimizing;
    private bool _disposed;
    private bool _fullScreenMode;
    private string? _minimizedContext;
    private DateTime _retryMinimizeAfter;

    public string? BehaviorError { get; private set; }

    public OverlayWindowManager(IMacWindowService windowService, IAppSettingsStore settingsStore,
        IClientWindowState? windowState = null)
    {
        _windowService = windowService;
        _settingsStore = settingsStore;
        _windowState = windowState ?? new ClientWindowState();
        _previewTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.0 / 5) };
        _previewTimer.Tick += (_, _) => RefreshPreviews();
        _previewTimer.Start();
        _stateTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _stateTimer.Tick += (_, _) => UpdateWindowState();
        _stateTimer.Start();
    }

    public void SyncOverlays(IReadOnlyList<ClientWindowInfo> clients, AppSettings settings,
        Func<ClientWindowInfo, Task> activateClientAsync)
    {
        _currentSettings = settings;
        _clients = clients;
        var fullScreen = settings.ShowOverFullScreenClients && FullScreenMode.IsAvailable;
        if (fullScreen != _fullScreenMode && FullScreenMode.Apply(fullScreen))
        {
            _fullScreenMode = fullScreen;
            foreach (var window in _windows.Values)
            {
                window.PositionChangedByUser -= OnOverlayPositionChanged;
                window.Close();
            }
            _windows.Clear();
        }
        var keysToKeep = new HashSet<string>();
        var y = 120;
        foreach (var client in clients)
        {
            var key = OverlayBehavior.ClientKey(client);
            keysToKeep.Add(key);
            if (!_windows.TryGetValue(key, out var overlay))
            {
                overlay = new OverlayThumbnailWindow();
                _windows[key] = overlay;
                overlay.Width = settings.ThumbnailWidth;
                overlay.Height = settings.ThumbnailHeight;
                overlay.PositionChangedByUser += OnOverlayPositionChanged;
                overlay.Show();
                overlay.SetLayoutPosition(GetPosition(key, y));
            }
            overlay.ApplySettings(settings);
            OverlayWindowSpaces.JoinAllSpaces(overlay, _fullScreenMode);
            overlay.BindClient(client, activateClientAsync);
            if (overlay.IsVisible) overlay.ConfigurePreview(_windowService);
            y += settings.ThumbnailHeight + 10;
        }
        foreach (var key in _windows.Keys.Where(k => !keysToKeep.Contains(k)).ToList())
        {
            _windows[key].PositionChangedByUser -= OnOverlayPositionChanged;
            _windows[key].Close();
            _windows.Remove(key);
        }
        UpdateWindowState();
    }

    private void UpdateWindowState()
    {
        if (_disposed) return;
        try
        {
            var active = OverlayBehavior.FindActive(_clients, _windowState.FrontmostProcessId);
            if (active is null) _minimizedContext = null;
            var owner = active is null ? _layoutOwner : OverlayBehavior.ClientKey(active);
            var layoutChanged = _uniqueLayout != _currentSettings.UniqueLayoutForEachClient
                || (_currentSettings.UniqueLayoutForEachClient && owner != _layoutOwner);
            // Never move or hide an overlay while its pointer gesture is in progress.
            if (layoutChanged && !_windows.Values.Any(w => w.IsInteracting))
            {
                _layoutOwner = owner;
                _uniqueLayout = _currentSettings.UniqueLayoutForEachClient;
                if (_uniqueLayout && owner is not null && _currentSettings.TrackClientLocations
                    && !_currentSettings.ClientLayouts.ContainsKey(owner))
                {
                    var snapshot = new Dictionary<string, OverlayPosition>();
                    var defaultY = 120;
                    foreach (var key in _windows.Keys)
                    {
                        var point = GetPosition(key, defaultY);
                        snapshot[key] = new OverlayPosition { X = point.X, Y = point.Y };
                        defaultY += _currentSettings.ThumbnailHeight + 10;
                    }
                    _currentSettings.ClientLayouts[owner] = snapshot;
                    _ = PersistLayoutAsync(owner, snapshot);
                }
                var y = 120;
                foreach (var (key, window) in _windows)
                {
                    window.SetLayoutPosition(GetPosition(key, y));
                    y += _currentSettings.ThumbnailHeight + 10;
                }
            }
            foreach (var overlay in _windows.Values)
            {
                if (overlay.Client is not { } client) continue;
                var isActive = OverlayBehavior.IsSame(client, active);
                overlay.SetActive(isActive);
                overlay.SetCapturePaused(isActive);
                var visible = OverlayBehavior.IsVisible(_currentSettings, client, active);
                if (visible || !overlay.IsInteracting) overlay.SetPreviewVisible(visible, _windowService);
            }
            if (!_currentSettings.MinimizeInactiveClients)
            {
                _minimizedContext = null;
                BehaviorError = null;
            }
            else if (active is not null && !_minimizing)
            {
                var context = $"{active.ProcessId}:{active.WindowId}|{string.Join(',', _clients.Select(c => c.WindowId))}";
                if (context != _minimizedContext || DateTime.UtcNow >= _retryMinimizeAfter)
                {
                    _minimizedContext = context;
                    _retryMinimizeAfter = DateTime.MaxValue;
                    _ = MinimizeInactiveAsync(active);
                }
            }
        }
        catch (Exception ex) { BehaviorError = $"Window behavior unavailable: {ex.Message}"; }
    }

    private async Task MinimizeInactiveAsync(ClientWindowInfo active)
    {
        _minimizing = true;
        try
        {
            if (!_windowState.HasAccessibility())
            {
                BehaviorError = "Minimizing clients requires Accessibility. Open Access & updates to allow it.";
                _retryMinimizeAfter = DateTime.UtcNow.AddSeconds(10);
                return;
            }
            BehaviorError = null;
            foreach (var client in _clients.ToArray())
            {
                if (_disposed || !_currentSettings.MinimizeInactiveClients
                    || _windowState.FrontmostProcessId != active.ProcessId) break;
                if (client.ProcessId == active.ProcessId) continue;
                var result = await _windowState.MinimizeAsync(client, active.ProcessId);
                if (result != 1)
                {
                    BehaviorError = "macOS could not minimize an EVE window. Check Accessibility or minimize it manually.";
                    _retryMinimizeAfter = DateTime.UtcNow.AddSeconds(10);
                }
            }
        }
        catch (Exception ex)
        {
            BehaviorError = $"Unable to minimize clients: {ex.Message}";
            _retryMinimizeAfter = DateTime.UtcNow.AddSeconds(10);
        }
        finally { _minimizing = false; }
    }

    private PixelPoint GetPosition(string key, int defaultY)
    {
        if (_currentSettings.TrackClientLocations)
        {
            if (_currentSettings.UniqueLayoutForEachClient && _layoutOwner is not null
                && _currentSettings.ClientLayouts.TryGetValue(_layoutOwner, out var layout)
                && layout.TryGetValue(key, out var unique)) return new PixelPoint(unique.X, unique.Y);
            if (_currentSettings.OverlayPositions.TryGetValue(key, out var saved)) return new PixelPoint(saved.X, saved.Y);
        }
        return new PixelPoint(30, defaultY);
    }

    private void OnOverlayPositionChanged(ClientWindowInfo client, PixelPoint position)
    {
        if (!_currentSettings.TrackClientLocations) return;
        var key = OverlayBehavior.ClientKey(client);
        var saved = new OverlayPosition { X = position.X, Y = position.Y };
        var owner = _currentSettings.UniqueLayoutForEachClient ? _layoutOwner : null;
        if (owner is null) _currentSettings.OverlayPositions[key] = saved;
        else
        {
            if (!_currentSettings.ClientLayouts.TryGetValue(owner, out var layout))
                _currentSettings.ClientLayouts[owner] = layout = new();
            layout[key] = saved;
        }
        _ = PersistPositionAsync(owner, key, saved);
    }

    private async Task PersistPositionAsync(string? owner, string key, OverlayPosition position)
    {
        try
        {
            await _settingsStore.UpdateAsync(stored =>
            {
                if (owner is null) stored.OverlayPositions[key] = position;
                else
                {
                    if (!stored.ClientLayouts.TryGetValue(owner, out var layout))
                        stored.ClientLayouts[owner] = layout = new();
                    layout[key] = position;
                }
                return stored;
            });
        }
        catch { BehaviorError = "Unable to save preview positions."; }
    }

    private async Task PersistLayoutAsync(string owner, Dictionary<string, OverlayPosition> snapshot)
    {
        var copy = new Dictionary<string, OverlayPosition>(snapshot);
        try
        {
            await _settingsStore.UpdateAsync(stored =>
            {
                stored.ClientLayouts[owner] = copy;
                return stored;
            });
        }
        catch { BehaviorError = "Unable to save client layout."; }
    }

    private void RefreshPreviews()
    {
        foreach (var overlay in _windows.Values)
            if (overlay.IsVisible) overlay.RefreshPreview();
    }

    public void Dispose()
    {
        _disposed = true;
        _previewTimer.Stop();
        _stateTimer.Stop();
        foreach (var window in _windows.Values)
        {
            window.PositionChangedByUser -= OnOverlayPositionChanged;
            window.Close();
        }
        _windows.Clear();
    }
}
