using System;
using System.IO;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using EveOPreview.Mac.Services;
using EveOPreview.Mac.ViewModels;

namespace EveOPreview.Mac.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        Opened += OnOpened;
        SizeChanged += OnSizeChanged;
        ActualThemeVariantChanged += (_, _) => { if (IsVisible) WindowMaterial.TryApply(this); };
    }

    private void OnOpened(object? sender, EventArgs e)
    {
        UpdateResponsiveLayout();
        if (OperatingSystem.IsMacOS() && TryGetPlatformHandle()?.HandleDescriptor == "NSWindow")
        {
            TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
            if (WindowMaterial.TryApply(this) > 0) Background = Brushes.Transparent;
            else TransparencyLevelHint = [WindowTransparencyLevel.None];
        }
    }

    private void OnSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        UpdateResponsiveLayout();
    }

    private void UpdateResponsiveLayout()
    {
        var compact = Bounds.Width < 650;
        if (this.FindControl<TabControl>("Navigation") is { } navigation)
        {
            navigation.TabStripPlacement = compact ? Dock.Top : Dock.Left;
            foreach (var item in navigation.Items)
            {
                if (item is not TabItem tab) continue;
                tab.MinWidth = compact ? 0 : 120;
                tab.Padding = new Avalonia.Thickness(compact ? 9 : 12, 8);
                if (tab.Content is Control content)
                    content.Margin = compact ? new Avalonia.Thickness(0, 14, 0, 0) : new Avalonia.Thickness(22, 0, 0, 0);
            }
        }
    }

    private async void OnShowDownloadClicked(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel { DownloadedUpdatePath: { } path } viewModel) return;
        try { await Launcher.LaunchUriAsync(new Uri(Path.GetDirectoryName(path)! + Path.DirectorySeparatorChar)); }
        catch (Exception) { viewModel.UpdateStatus = "Unable to open Downloads. Check the app's Updates folder."; }
    }

    private async void OnScreenRecordingClicked(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button button || DataContext is not MainWindowViewModel viewModel)
        {
            return;
        }

        button.IsEnabled = false;
        try
        {
            var error = NativeWindowCapture.CheckPermission(request: true);
            viewModel.NeedsScreenRecordingPermission = error is not null;
            if (error is null)
            {
                await viewModel.RefreshClientsCommand.ExecuteAsync(null);
                viewModel.ScreenRecordingHelp = "Screen Recording is allowed.";
                return;
            }

            var opened = await Launcher.LaunchUriAsync(new Uri(
                "x-apple.systempreferences:com.apple.preference.security?Privacy_ScreenCapture"));
            viewModel.ScreenRecordingHelp = opened
                ? "Enable EVE-O Preview in Screen & System Audio Recording. If it is missing, click + and select this app. Then quit and reopen it."
                : "Open System Settings > Privacy & Security > Screen & System Audio Recording, enable EVE-O Preview, then quit and reopen the app.";
        }
        catch (Exception ex)
        {
            viewModel.ScreenRecordingHelp = $"Unable to open permissions: {ex.Message}. Open Screen Recording in System Settings manually.";
        }
        finally
        {
            button.IsEnabled = true;
        }
    }

    private async void OnAccessibilityClicked(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel viewModel) return;
        try
        {
            if (NativeWindowState.HasAccessibility(request: true))
            {
                viewModel.Status = "Accessibility is allowed.";
                return;
            }
            await Launcher.LaunchUriAsync(new Uri(
                "x-apple.systempreferences:com.apple.preference.security?Privacy_Accessibility"));
            viewModel.Status = "Enable EVE-O Preview in Accessibility to minimize inactive clients.";
        }
        catch (Exception ex) { viewModel.Status = $"Unable to open Accessibility settings: {ex.Message}"; }
    }
}
