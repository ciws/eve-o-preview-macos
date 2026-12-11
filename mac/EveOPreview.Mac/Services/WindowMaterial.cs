using System;
using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Styling;

namespace EveOPreview.Mac.Services;

public static class WindowMaterial
{
    public static int TryApply(Window window)
    {
        if (!OperatingSystem.IsMacOS() || window.TryGetPlatformHandle() is not { HandleDescriptor: "NSWindow" } handle) return 0;
        try { return eop_apply_window_material(handle.Handle, window.ActualThemeVariant == ThemeVariant.Dark ? 1 : 0); }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException) { return 0; }
    }

    [DllImport("EveCapture")]
    private static extern int eop_apply_window_material(IntPtr window, int dark);
}
