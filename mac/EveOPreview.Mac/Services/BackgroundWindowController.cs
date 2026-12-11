using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

namespace EveOPreview.Mac.Services;

// Only the settings window is hidden. Overlay windows and their timers remain alive.
public sealed class BackgroundWindowController : IDisposable
{
    private readonly Window _window;
    private bool _exiting;
    public bool IsAvailable { get; set; }

    public BackgroundWindowController(Window window)
    {
        _window = window;
        window.Closing += OnClosing;
        window.PropertyChanged += OnPropertyChanged;
    }

    public void Show()
    {
        if (_exiting) return;
        if (_window.WindowState == WindowState.Minimized) _window.WindowState = WindowState.Normal;
        _window.Show();
        _window.Activate();
    }

    public void Hide()
    {
        if (IsAvailable && !_exiting) _window.Hide();
    }

    public void PrepareToExit() => _exiting = true;

    private void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        if (!IsAvailable || _exiting || e.CloseReason is WindowCloseReason.ApplicationShutdown or WindowCloseReason.OSShutdown) return;
        e.Cancel = true;
        Hide();
    }

    private void OnPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == Window.WindowStateProperty && _window.WindowState == WindowState.Minimized && IsAvailable)
            Dispatcher.UIThread.Post(() => { if (!_exiting && _window.WindowState == WindowState.Minimized) Hide(); });
    }

    public void Dispose()
    {
        _window.Closing -= OnClosing;
        _window.PropertyChanged -= OnPropertyChanged;
    }
}
