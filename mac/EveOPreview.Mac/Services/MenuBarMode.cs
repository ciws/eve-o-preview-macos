using System;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform;
using Avalonia.Threading;

namespace EveOPreview.Mac.Services;

// "Show thumbnails over full-screen clients" mode. macOS only lets an accessory
// app (no Dock icon) place windows over another app's full-screen Space, so this
// mode switches the app to the accessory activation policy. Without a Dock icon,
// a menu-bar icon provides Show and Quit, and closing the main window hides it
// instead of leaving the app unreachable.
internal static class MenuBarMode
{
    private const long ActivationPolicyRegular = 0;
    private const long ActivationPolicyAccessory = 1;

    private static TrayIcon? _trayIcon;

    public static bool Enabled { get; private set; }

    // Read before Avalonia starts, so the Dock icon doesn't flash at launch.
    public static bool ReadSavedSetting()
    {
        try
        {
            return new JsonAppSettingsStore().LoadAsync().GetAwaiter().GetResult().ShowOverFullScreenClients;
        }
        catch
        {
            return false;
        }
    }

    private static Action? _recreateThumbnails;

    public static void Initialize(Application app, IClassicDesktopStyleApplicationLifetime desktop, Window mainWindow, Action recreateThumbnails)
    {
        if (!OperatingSystem.IsMacOS())
        {
            return;
        }

        _recreateThumbnails = recreateThumbnails;
        var showItem = new NativeMenuItem("Show EVE-O Preview");
        showItem.Click += (_, _) => ShowMainWindow(mainWindow);
        var quitItem = new NativeMenuItem("Quit EVE-O Preview");
        quitItem.Click += (_, _) => desktop.Shutdown();

        _trayIcon = new TrayIcon
        {
            ToolTipText = "EVE-O Preview",
            Menu = new NativeMenu { showItem, new NativeMenuItemSeparator(), quitItem },
            IsVisible = Enabled,
        };
        try
        {
            _trayIcon.Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://EveOPreview.Mac/Assets/menubar-icon.png")));
        }
        catch
        {
            // Without the image the menu-bar item still works, shown as an empty slot.
        }
        MacOSProperties.SetIsTemplateIcon(_trayIcon, true);
        TrayIcon.SetIcons(app, new TrayIcons { _trayIcon });

        mainWindow.Closing += (_, e) =>
        {
            if (Enabled && !e.IsProgrammatic && e.CloseReason == WindowCloseReason.WindowClosing)
            {
                e.Cancel = true;
                mainWindow.Hide();
            }
        };
    }

    public static void Apply(bool enabled)
    {
        var turnedOn = enabled && !Enabled;
        Enabled = enabled;
        if (_trayIcon is not null)
        {
            _trayIcon.IsVisible = enabled;
        }

        SetActivationPolicy(enabled ? ActivationPolicyAccessory : ActivationPolicyRegular);

        // Thumbnails created while the app was a regular app never join full-screen
        // Spaces, even after the switch. Recreate them under the accessory policy.
        if (turnedOn && _recreateThumbnails is not null)
        {
            Dispatcher.UIThread.Post(_recreateThumbnails);
        }
    }

    private static void ShowMainWindow(Window mainWindow)
    {
        if (mainWindow.WindowState == WindowState.Minimized)
        {
            mainWindow.WindowState = WindowState.Normal;
        }

        mainWindow.Show();
        ActivateApp();
        mainWindow.Activate();
    }

    private static void SetActivationPolicy(long policy)
    {
        if (!OperatingSystem.IsMacOS())
        {
            return;
        }

        try
        {
            var app = SharedApplication();
            if (app == IntPtr.Zero) return;
            if (objc_msgSend_Long(app, sel_registerName("activationPolicy")) != policy)
            {
                objc_msgSend_Bool_Long(app, sel_registerName("setActivationPolicy:"), policy);
            }
        }
        catch
        {
            // Best effort: keep the current policy.
        }
    }

    private static void ActivateApp()
    {
        try
        {
            var app = SharedApplication();
            if (app != IntPtr.Zero)
            {
                objc_msgSend_Void_Bool(app, sel_registerName("activateIgnoringOtherApps:"), true);
            }
        }
        catch
        {
            // Ignore: the window is still shown.
        }
    }

    private static IntPtr SharedApplication() =>
        objc_msgSend_IntPtr(objc_getClass("NSApplication"), sel_registerName("sharedApplication"));

    [DllImport("/usr/lib/libobjc.A.dylib")]
    private static extern IntPtr objc_getClass(string name);

    [DllImport("/usr/lib/libobjc.A.dylib")]
    private static extern IntPtr sel_registerName(string name);

    [DllImport("/usr/lib/libobjc.A.dylib", EntryPoint = "objc_msgSend")]
    private static extern IntPtr objc_msgSend_IntPtr(IntPtr receiver, IntPtr selector);

    [DllImport("/usr/lib/libobjc.A.dylib", EntryPoint = "objc_msgSend")]
    private static extern long objc_msgSend_Long(IntPtr receiver, IntPtr selector);

    [DllImport("/usr/lib/libobjc.A.dylib", EntryPoint = "objc_msgSend")]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool objc_msgSend_Bool_Long(IntPtr receiver, IntPtr selector, long value);

    [DllImport("/usr/lib/libobjc.A.dylib", EntryPoint = "objc_msgSend")]
    private static extern void objc_msgSend_Void_Bool(IntPtr receiver, IntPtr selector, [MarshalAs(UnmanagedType.I1)] bool value);
}
