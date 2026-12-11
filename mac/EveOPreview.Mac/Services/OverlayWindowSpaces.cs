using System;
using System.Runtime.InteropServices;
using Avalonia.Controls;

namespace EveOPreview.Mac.Services;

// Lets a thumbnail window appear on every Space, including over EVE clients in
// macOS full screen. Without this, thumbnails only exist on the desktop Space they
// were opened on and vanish when a full-screen client is brought forward.
internal static class OverlayWindowSpaces
{
    private const ulong CanJoinAllSpaces = 1UL << 0;
    private const ulong MoveToActiveSpace = 1UL << 1;
    private const ulong FullScreenAuxiliary = 1UL << 8;
    private const ulong CanJoinAllApplications = 1UL << 18;

    // CGWindowLevelKey values. Levels are looked up at run time rather than
    // hard-coded, because Apple does not guarantee the numbers.
    private const int NormalWindowLevelKey = 4;
    private const int FloatingWindowLevelKey = 5;
    private const int ScreenSaverWindowLevelKey = 13;

    public static void JoinAllSpaces(Window window, bool aboveFullScreenClients)
    {
        if (!OperatingSystem.IsMacOS() || !aboveFullScreenClients)
        {
            return;
        }

        try
        {
            var handle = window.TryGetPlatformHandle();
            if (handle is null || handle.Handle == IntPtr.Zero
                || !string.Equals(handle.HandleDescriptor, "NSWindow", StringComparison.Ordinal))
            {
                return;
            }

            var behaviorSelector = sel_registerName("collectionBehavior");
            var current = objc_msgSend_ULong(handle.Handle, behaviorSelector);
            // CanJoinAllSpaces and MoveToActiveSpace are mutually exclusive.
            // Stage Manager roles and full-screen roles have mutually exclusive bits.
            const ulong conflictingRoles = (1UL << 7) | (1UL << 9) | (1UL << 16) | (1UL << 17);
            var wanted = (current & ~(MoveToActiveSpace | conflictingRoles)) | CanJoinAllSpaces | FullScreenAuxiliary;
            if (OperatingSystem.IsMacOSVersionAtLeast(13)) wanted |= CanJoinAllApplications;
            if (wanted != current)
            {
                objc_msgSend_Void_ULong(handle.Handle, sel_registerName("setCollectionBehavior:"), wanted);
            }

            // A focused EVE client in full screen sits at the status-bar level (25).
            // With "Show thumbnails over full-screen clients" on, raise thumbnails to the
            // screen-saver level, which Apple DTS advises for overlays above full-screen
            // content (it also needs the app to run as an accessory app: MenuBarMode).
            // Otherwise keep the level Avalonia's Topmost would give, so thumbnails don't
            // cover menus and system UI for people who don't use full screen.
            var wantedLevel = (long)CGWindowLevelForKey(aboveFullScreenClients
                ? ScreenSaverWindowLevelKey
                : window.Topmost ? FloatingWindowLevelKey : NormalWindowLevelKey);
            if (objc_msgSend_Long(handle.Handle, sel_registerName("level")) != wantedLevel)
            {
                objc_msgSend_Void_Long(handle.Handle, sel_registerName("setLevel:"), wantedLevel);
            }
        }
        catch
        {
            // Best effort: if the native window isn't reachable, thumbnails keep the
            // default behavior (visible on the desktop Space only).
        }
    }

    [DllImport("/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics")]
    private static extern int CGWindowLevelForKey(int key);

    [DllImport("/usr/lib/libobjc.A.dylib")]
    private static extern IntPtr sel_registerName(string name);

    [DllImport("/usr/lib/libobjc.A.dylib", EntryPoint = "objc_msgSend")]
    private static extern ulong objc_msgSend_ULong(IntPtr receiver, IntPtr selector);

    [DllImport("/usr/lib/libobjc.A.dylib", EntryPoint = "objc_msgSend")]
    private static extern void objc_msgSend_Void_ULong(IntPtr receiver, IntPtr selector, ulong value);

    [DllImport("/usr/lib/libobjc.A.dylib", EntryPoint = "objc_msgSend")]
    private static extern long objc_msgSend_Long(IntPtr receiver, IntPtr selector);

    [DllImport("/usr/lib/libobjc.A.dylib", EntryPoint = "objc_msgSend")]
    private static extern void objc_msgSend_Void_Long(IntPtr receiver, IntPtr selector, long value);
}
