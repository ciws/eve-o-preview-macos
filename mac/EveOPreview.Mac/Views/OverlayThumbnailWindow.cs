using System;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Immutable;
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
    private IMacWindowService? _windowService;
    // Last frame of a capture that was stopped, shown until a new capture delivers a frame.
    private WriteableBitmap? _heldFrame;
    private int _heldWindowId;
    private bool _pauseRequested;
    private bool _capturePaused;
    private Func<ClientWindowInfo, Task>? _activateClientAsync;

    // Pointer travel (in pixels) before a press counts as a drag instead of a click.
    private const int DragThreshold = 4;
    private PixelPoint? _dragStartPointer;
    private PixelPoint _dragStartPosition;
    private bool _isDragging;

    // Frame and active-client styling (Overlay tab: "Show frames", "Highlight active client").
    private static readonly IBrush FrameBrush = new ImmutableSolidColorBrush(Color.FromRgb(60, 60, 60));
    private static readonly IBrush ActiveFrameBrush = new ImmutableSolidColorBrush(Color.FromRgb(61, 165, 255));
    private static readonly IBrush HeaderBrush = new ImmutableSolidColorBrush(Color.FromRgb(24, 24, 24));
    private static readonly IBrush ActiveHeaderBrush = new ImmutableSolidColorBrush(Color.FromRgb(22, 78, 128));
    private bool _showFrames = true;
    private bool _highlightActiveClient = true;
    private bool _isActive;

    public event Action<ClientWindowInfo, PixelPoint>? PositionChangedByUser;

    public OverlayThumbnailWindow()
    {
        SystemDecorations = SystemDecorations.None;
        ShowInTaskbar = false;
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

    public void SetAppearance(bool showFrames, bool highlightActiveClient)
    {
        if (_showFrames == showFrames && _highlightActiveClient == highlightActiveClient) return;
        _showFrames = showFrames;
        _highlightActiveClient = highlightActiveClient;
        ApplyFrameStyle();
    }

    // Marks this thumbnail as the client that's currently in front.
    public void SetActive(bool isActive)
    {
        if (_isActive == isActive) return;
        _isActive = isActive;
        ApplyFrameStyle();
    }

    // The active client's thumbnail is highlighted and ignores clicks, so it can't be
    // chosen by mistake. It can still be dragged.
    private bool IsMarkedActive => _isActive && _highlightActiveClient;

    private void ApplyFrameStyle()
    {
        if (IsMarkedActive)
        {
            _root.BorderBrush = ActiveFrameBrush;
            _root.BorderThickness = new Thickness(3);
            _header.Background = ActiveHeaderBrush;
            return;
        }

        _root.BorderBrush = FrameBrush;
        _root.BorderThickness = new Thickness(_showFrames ? 1 : 0);
        _header.Background = HeaderBrush;
    }

    public void ConfigurePreview(IMacWindowService windowService)
    {
        _windowService = windowService;
        if (Client is null || _capturePaused) return;
        var size = new PixelSize(
            Math.Clamp((int)Math.Ceiling(Width * RenderScaling), 2, 1280),
            Math.Clamp((int)Math.Ceiling(Height * RenderScaling), 2, 800));
        if (_capture?.WindowId == Client.WindowId && _capture.Size == size) return;
        var sameWindow = (_capture?.WindowId ?? _heldWindowId) == Client.WindowId;
        if (sameWindow)
        {
            // Same client at a new size (e.g. moved to a monitor with different scaling):
            // keep its last frame on screen while the new capture starts.
            HoldCurrentFrame();
        }
        else
        {
            ReleaseHeldFrame();
            _previewImage.Source = null;
        }
        _capture?.Dispose();
        _capture = Client.WindowId > 0 ? windowService.CreateWindowPreview(Client.WindowId, size) : null;
        _captureStatus.Text = _capture?.Error ?? "Starting native preview...";
        _captureStatus.IsVisible = _heldFrame is null || _capture?.Error is not null;
    }

    // The focused client's window is already on screen, so its thumbnail doesn't need
    // a live capture. Stopping it reduces load on the window server. The thumbnail
    // keeps its last frame and resumes live updates when the client loses focus.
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
        // Pause only once there is a frame to keep showing, so the thumbnail never blanks.
        if (!_pauseRequested || _capturePaused || _previewImage.Source is null) return;
        HoldCurrentFrame();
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
        if (_heldFrame is null) return;
        if (ReferenceEquals(_previewImage.Source, _heldFrame)) _previewImage.Source = null;
        _heldFrame.Dispose();
        _heldFrame = null;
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
            if (_heldFrame is not null)
            {
                _heldFrame.Dispose();
                _heldFrame = null;
            }
            ApplyPendingPause();
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        _previewImage.Source = null;
        _capture?.Dispose();
        _capture = null;
        _heldFrame?.Dispose();
        _heldFrame = null;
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

        _dragStartPointer = this.PointToScreen(e.GetPosition(this));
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

        if (IsMarkedActive)
        {
            return;
        }

        if (_activateClientAsync is not null)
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
