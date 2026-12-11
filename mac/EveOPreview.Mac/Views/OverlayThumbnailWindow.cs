using System;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using EveOPreview.Mac.Models;
using EveOPreview.Mac.Services;

namespace EveOPreview.Mac.Views;

public sealed class OverlayThumbnailWindow : Window
{
    private readonly Border _root;
    private readonly Border _header;
    private readonly TextBlock _title;
    private readonly Image _previewImage;
    private readonly TextBlock _captureStatus;
    private NativeWindowCapture? _capture;
    private Func<ClientWindowInfo, Task>? _activateClientAsync;

    // Pointer travel (in pixels) before a press counts as a drag instead of a click.
    private const int DragThreshold = 4;
    private PixelPoint? _dragStartPointer;
    private PixelPoint _dragStartPosition;
    private bool _isDragging;
    private AppSettings _settings = new();
    private IMacWindowService? _windowService;
    private PixelPoint? _zoomAnchor;
    private bool _active;
    private WriteableBitmap? _heldFrame;
    private int _heldWindowId;
    private bool _pauseRequested;
    private bool _capturePaused;

    public bool IsInteracting => _dragStartPointer is not null;

    public event Action<ClientWindowInfo, PixelPoint>? PositionChangedByUser;

    public OverlayThumbnailWindow()
    {
        SystemDecorations = SystemDecorations.None;
        ShowInTaskbar = false;
        ShowActivated = false;
        CanResize = false;
        Topmost = true;
        Background = Brushes.Transparent;

        _title = new TextBlock
        {
            Foreground = Brushes.White,
            FontSize = 14,
            Margin = new Thickness(8, 4),
            TextTrimming = TextTrimming.CharacterEllipsis,
        };

        _header = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(24, 24, 24)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(50, 50, 50)),
            BorderThickness = new Thickness(0, 0, 0, 1),
            Child = _title,
            Cursor = new Cursor(StandardCursorType.SizeAll),
        };

        _previewImage = new Image
        {
            Stretch = Stretch.UniformToFill,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
        };

        _captureStatus = new TextBlock
        {
            Foreground = Brushes.White,
            TextWrapping = TextWrapping.Wrap,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(10),
            FontSize = 12,
            Text = "Starting native preview...",
        };
        var previewContent = new Grid();
        previewContent.Children.Add(_previewImage);
        previewContent.Children.Add(_captureStatus);
        var previewContainer = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(10, 10, 10)),
            Child = previewContent,
        };

        var layout = new Grid
        {
            RowDefinitions = new RowDefinitions("Auto,*"),
        };
        layout.Children.Add(_header);
        Grid.SetRow(previewContainer, 1);
        layout.Children.Add(previewContainer);

        _root = new Border
        {
            BorderBrush = new SolidColorBrush(Color.FromRgb(60, 60, 60)),
            BorderThickness = new Thickness(1),
            Background = new SolidColorBrush(Color.FromRgb(0, 0, 0)),
            Child = layout,
        };

        Content = _root;

        _root.PointerPressed += RootOnPointerPressed;
        _root.PointerMoved += RootOnPointerMoved;
        _root.PointerReleased += RootOnPointerReleased;
        _root.PointerCaptureLost += RootOnPointerCaptureLost;
        _root.PointerEntered += (_, _) => SetZoom(true);
        _root.PointerExited += (_, _) => { if (!IsInteracting) SetZoom(false); };
    }

    public ClientWindowInfo? Client { get; private set; }

    public void BindClient(ClientWindowInfo client, Func<ClientWindowInfo, Task> activateClientAsync)
    {
        Client = client;
        _activateClientAsync = activateClientAsync;
        _title.Text = client.WindowTitle;
    }

    public void SetOverlayHeaderVisible(bool isVisible)
    {
        _header.IsVisible = isVisible;
    }

    public void ApplySettings(AppSettings settings)
    {
        _settings = settings;
        Opacity = Math.Clamp(settings.ThumbnailOpacity / 100.0, 0.2, 1);
        Topmost = settings.PreviewsAlwaysOnTop;
        SetOverlayHeaderVisible(settings.ShowOverlay);
        if (!settings.ZoomOnHover) SetZoom(false);
        if (_zoomAnchor is null)
        {
            Width = settings.ThumbnailWidth;
            Height = settings.ThumbnailHeight;
        }
        else ApplyZoomGeometry();
        SetActive(_active);
    }

    public void SetActive(bool active)
    {
        _active = active;
        var highlighted = active && _settings.HighlightActiveClient;
        _root.BorderThickness = new Thickness(_settings.ShowFrames ? (highlighted ? 2 : 1) : 0);
        _root.BorderBrush = highlighted ? Brushes.Orange : new SolidColorBrush(Color.FromRgb(60, 60, 60));
        _header.Background = new SolidColorBrush(highlighted ? Color.FromRgb(100, 55, 0) : Color.FromRgb(24, 24, 24));
        _title.FontWeight = highlighted ? FontWeight.Bold : FontWeight.Normal;
    }

    public void SetLayoutPosition(PixelPoint position)
    {
        SetZoom(false);
        var area = (Screens.ScreenFromPoint(position) ?? Screens.Primary)?.WorkingArea;
        if (area is { } bounds)
        {
            position = new PixelPoint(
                Math.Clamp(position.X, bounds.X, Math.Max(bounds.X, bounds.Right - (int)Math.Ceiling(Width * RenderScaling))),
                Math.Clamp(position.Y, bounds.Y, Math.Max(bounds.Y, bounds.Bottom - (int)Math.Ceiling(Height * RenderScaling))));
        }
        Position = position;
    }

    private void SetZoom(bool enabled)
    {
        if (!enabled && _zoomAnchor is null) return;
        if (enabled)
        {
            if (!_settings.ZoomOnHover || IsInteracting || _zoomAnchor is not null) return;
            _zoomAnchor = Position;
            ApplyZoomGeometry();
        }
        else if (_zoomAnchor is { } anchor)
        {
            _zoomAnchor = null;
            Width = _settings.ThumbnailWidth;
            Height = _settings.ThumbnailHeight;
            Position = anchor;
        }
        if (_windowService is not null) ConfigurePreview(_windowService);
    }

    private void ApplyZoomGeometry()
    {
        if (_zoomAnchor is not { } anchor) return;
        var screen = Screens.ScreenFromPoint(anchor) ?? Screens.Primary;
        if (screen is null) return;
        var area = screen.WorkingArea;
        var scale = OverlayBehavior.ZoomScale(_settings.ZoomFactor, _settings.ThumbnailWidth,
            _settings.ThumbnailHeight, area.Width / RenderScaling, area.Height / RenderScaling);
        Width = _settings.ThumbnailWidth * scale;
        Height = _settings.ThumbnailHeight * scale;
        Position = new PixelPoint(
            Math.Clamp(anchor.X, area.X, Math.Max(area.X, area.Right - (int)Math.Ceiling(Width * RenderScaling))),
            Math.Clamp(anchor.Y, area.Y, Math.Max(area.Y, area.Bottom - (int)Math.Ceiling(Height * RenderScaling))));
    }

    public void ConfigurePreview(IMacWindowService windowService)
    {
        _windowService = windowService;
        if (Client is null || !IsVisible) return;
        if (_capturePaused && _heldWindowId == Client.WindowId) return;
        _capturePaused = false;
        var size = new PixelSize(
            Math.Clamp((int)Math.Ceiling(Width * RenderScaling), 2, 1280),
            Math.Clamp((int)Math.Ceiling(Height * RenderScaling), 2, 800));
        if (_capture?.WindowId == Client.WindowId && _capture.Size == size) return;
        var sameWindow = (_capture?.WindowId ?? _heldWindowId) == Client.WindowId;
        if (sameWindow) HoldCurrentFrame();
        else
        {
            _previewImage.Source = null;
            ReleaseHeldFrame();
        }
        _capture?.Dispose();
        _capture = Client.WindowId > 0 ? windowService.CreateWindowPreview(Client.WindowId, size) : null;
        _captureStatus.Text = _capture?.Error ?? "Starting native preview...";
        _captureStatus.IsVisible = _heldFrame is null || _capture?.Error is not null;
    }

    public void SetCapturePaused(bool paused)
    {
        _pauseRequested = paused;
        if (!paused && _capturePaused)
        {
            _capturePaused = false;
            if (_windowService is not null) ConfigurePreview(_windowService);
        }
    }

    private void ApplyPendingPause()
    {
        if (!_pauseRequested || _capturePaused || _previewImage.Source is null) return;
        HoldCurrentFrame();
        if (_heldFrame is null) return;
        _capture?.Dispose();
        _capture = null;
        _capturePaused = true;
        _captureStatus.IsVisible = false;
    }

    private void HoldCurrentFrame()
    {
        var frame = _capture?.DetachLatestFrame();
        if (frame is null) return;
        _heldWindowId = _capture!.WindowId;
        var previous = _heldFrame;
        _heldFrame = frame;
        _previewImage.Source = frame;
        if (previous is not null && !ReferenceEquals(previous, frame)) previous.Dispose();
    }

    private void ReleaseHeldFrame()
    {
        if (ReferenceEquals(_previewImage.Source, _heldFrame)) _previewImage.Source = null;
        _heldFrame?.Dispose();
        _heldFrame = null;
        _heldWindowId = 0;
    }

    public void SetPreviewVisible(bool visible, IMacWindowService windowService)
    {
        if (visible == IsVisible) return;
        if (visible)
        {
            Show();
            ConfigurePreview(windowService);
        }
        else
        {
            SetZoom(false);
            Hide();
            _previewImage.Source = null;
            _capture?.Dispose();
            _capture = null;
            _capturePaused = false;
            ReleaseHeldFrame();
        }
    }

    public void RefreshPreview()
    {
        if (_capture is null) return;
        var bitmap = _capture.GetLatestFrame();
        if (_capture.Error is not null)
        {
            _captureStatus.Text = _capture.Error;
            _captureStatus.IsVisible = true;
            return;
        }
        if (bitmap is not null)
        {
            _previewImage.Source = bitmap;
            _previewImage.InvalidateVisual();
            _captureStatus.IsVisible = false;
            ReleaseHeldFrame();
            ApplyPendingPause();
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        _previewImage.Source = null;
        _capture?.Dispose();
        _capture = null;
        ReleaseHeldFrame();
        base.OnClosed(e);
    }

    // Dragging is handled manually rather than with BeginMoveDrag: on macOS
    // BeginMoveDrag returns before the drag finishes, so a moved thumbnail
    // looked like a click and its new position was never saved.
    private void RootOnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        var point = e.GetCurrentPoint(_root);
        if (!point.Properties.IsLeftButtonPressed)
        {
            return;
        }

        var pointer = this.PointToScreen(e.GetPosition(this));
        SetZoom(false);
        _dragStartPointer = pointer;
        _dragStartPosition = Position;
        _isDragging = false;
        e.Pointer.Capture(_root);
        e.Handled = true;
    }

    private void RootOnPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_dragStartPointer is not { } start)
        {
            return;
        }

        var current = this.PointToScreen(e.GetPosition(this));
        var deltaX = current.X - start.X;
        var deltaY = current.Y - start.Y;
        if (!_isDragging && Math.Abs(deltaX) < DragThreshold && Math.Abs(deltaY) < DragThreshold)
        {
            return;
        }

        _isDragging = true;
        Position = new PixelPoint(_dragStartPosition.X + deltaX, _dragStartPosition.Y + deltaY);
        e.Handled = true;
    }

    private async void RootOnPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_dragStartPointer is null)
        {
            return;
        }

        var wasDragging = _isDragging;
        _dragStartPointer = null;
        _isDragging = false;
        e.Pointer.Capture(null);
        e.Handled = true;

        if (Client is null)
        {
            return;
        }

        if (wasDragging)
        {
            PositionChangedByUser?.Invoke(Client, Position);
            return;
        }

        if (_activateClientAsync is not null && !(_active && _settings.HighlightActiveClient))
        {
            await _activateClientAsync(Client);
        }
    }

    private void RootOnPointerCaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        // Capture can be lost mid-drag (e.g. the app is deactivated); keep where the
        // thumbnail ended up.
        if (_isDragging && Client is not null)
        {
            PositionChangedByUser?.Invoke(Client, Position);
        }

        _dragStartPointer = null;
        _isDragging = false;
    }
}
