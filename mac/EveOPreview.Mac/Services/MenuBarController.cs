using System;
using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using EveOPreview.Mac.ViewModels;

namespace EveOPreview.Mac.Services;

public sealed class MenuBarController : IDisposable
{
    private readonly TrayIcon _icon;
    public BackgroundWindowController WindowController { get; }

    public MenuBarController(Window window, MainWindowViewModel model, Action quit)
    {
        WindowController = new BackgroundWindowController(window);
        _icon = new TrayIcon { ToolTipText = "EVE-O Preview", Icon = CreateIcon() };
        MacOSProperties.SetIsTemplateIcon(_icon, true);
        var menu = new NativeMenu();
        var show = new NativeMenuItem("Show EVE-O Preview");
        show.Click += (_, _) => WindowController.Show();
        var hide = new NativeMenuItem("Hide settings window");
        hide.Click += (_, _) => WindowController.Hide();
        var refresh = new NativeMenuItem("Refresh clients") { Command = model.RefreshClientsCommand };
        var updates = new NativeMenuItem("Check for updates") { Command = model.CheckUpdatesCommand };
        var exit = new NativeMenuItem("Quit EVE-O Preview");
        exit.Click += (_, _) => quit();
        menu.Items.Add(show);
        menu.Items.Add(hide);
        menu.Items.Add(new NativeMenuItemSeparator());
        menu.Items.Add(refresh);
        menu.Items.Add(updates);
        menu.Items.Add(new NativeMenuItemSeparator());
        menu.Items.Add(exit);
        _icon.Menu = menu;
        _icon.IsVisible = true;
        WindowController.IsAvailable = _icon.NativeMenuExporter is not null;
    }

    private static WindowIcon CreateIcon()
    {
        using var bitmap = new RenderTargetBitmap(new PixelSize(32, 32), new Vector(96, 96));
        using (var context = bitmap.CreateDrawingContext())
        {
            var pen = new Pen(Brushes.Black, 2);
            context.DrawGeometry(null, pen, StreamGeometry.Parse("M 11,6 L 26,6 Q 28,6 28,8 L 28,19 Q 28,21 26,21 L 23,21 M 6,11 L 19,11 Q 21,11 21,13 L 21,24 Q 21,26 19,26 L 6,26 Q 4,26 4,24 L 4,13 Q 4,11 6,11 Z M 8,15 L 17,15"));
        }
        using var png = new MemoryStream();
        bitmap.Save(png);
        png.Position = 0;
        return new WindowIcon(png);
    }

    public void Dispose()
    {
        WindowController.PrepareToExit();
        WindowController.Dispose();
        _icon.Dispose();
    }
}
