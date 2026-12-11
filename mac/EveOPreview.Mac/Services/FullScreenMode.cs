using System;
using System.Runtime.InteropServices;

namespace EveOPreview.Mac.Services;

// Accessory mode is needed for overlays in another application's full-screen Space.
internal static class FullScreenMode
{
    public static bool IsAvailable { get; set; }

    public static bool ReadSavedSetting()
    {
        try { return new JsonAppSettingsStore().LoadAsync().GetAwaiter().GetResult().ShowOverFullScreenClients; }
        catch { return false; }
    }

    public static bool Apply(bool enabled)
    {
        if (!OperatingSystem.IsMacOS()) return false;
        try
        {
            var app = objc_msgSend(objc_getClass("NSApplication"), sel_registerName("sharedApplication"));
            if (app == IntPtr.Zero) return false;
            return SetPolicy(app, sel_registerName("setActivationPolicy:"), enabled ? 1 : 0);
        }
        catch { return false; }
    }

    [DllImport("/usr/lib/libobjc.A.dylib")]
    private static extern IntPtr objc_getClass(string name);
    [DllImport("/usr/lib/libobjc.A.dylib")]
    private static extern IntPtr sel_registerName(string name);
    [DllImport("/usr/lib/libobjc.A.dylib")]
    private static extern IntPtr objc_msgSend(IntPtr receiver, IntPtr selector);
    [DllImport("/usr/lib/libobjc.A.dylib", EntryPoint = "objc_msgSend")]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool SetPolicy(IntPtr receiver, IntPtr selector, long policy);
}
