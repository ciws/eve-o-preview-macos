using System;
using System.Runtime.InteropServices;

namespace EveOPreview.Mac.Services;

// Reads the process ID of the frontmost app from NSWorkspace, so thumbnails can
// mark the EVE client that's currently in front, however it got there
// (thumbnail click, Cmd-Tab or clicking into the client).
internal static class FrontmostApplication
{
    public static int GetProcessId()
    {
        if (!OperatingSystem.IsMacOS())
        {
            return 0;
        }

        var workspaceClass = objc_getClass("NSWorkspace");
        if (workspaceClass == IntPtr.Zero)
        {
            return 0;
        }

        var workspace = objc_msgSend_IntPtr(workspaceClass, sel_registerName("sharedWorkspace"));
        if (workspace == IntPtr.Zero)
        {
            return 0;
        }

        var application = objc_msgSend_IntPtr(workspace, sel_registerName("frontmostApplication"));
        if (application == IntPtr.Zero)
        {
            return 0;
        }

        return objc_msgSend_Int(application, sel_registerName("processIdentifier"));
    }

    [DllImport("/usr/lib/libobjc.A.dylib")]
    private static extern IntPtr objc_getClass(string name);

    [DllImport("/usr/lib/libobjc.A.dylib")]
    private static extern IntPtr sel_registerName(string name);

    [DllImport("/usr/lib/libobjc.A.dylib", EntryPoint = "objc_msgSend")]
    private static extern IntPtr objc_msgSend_IntPtr(IntPtr receiver, IntPtr selector);

    [DllImport("/usr/lib/libobjc.A.dylib", EntryPoint = "objc_msgSend")]
    private static extern int objc_msgSend_Int(IntPtr receiver, IntPtr selector);
}
