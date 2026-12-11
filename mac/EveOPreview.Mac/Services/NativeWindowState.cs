using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using EveOPreview.Mac.Models;

namespace EveOPreview.Mac.Services;

public interface IClientWindowState
{
    int FrontmostProcessId { get; }
    bool HasAccessibility();
    Task<int> MinimizeAsync(ClientWindowInfo client, int expectedForegroundPid);
}

public sealed class ClientWindowState : IClientWindowState
{
    public int FrontmostProcessId => NativeWindowState.FrontmostProcessId;
    public bool HasAccessibility() => NativeWindowState.HasAccessibility();
    public Task<int> MinimizeAsync(ClientWindowInfo client, int expectedForegroundPid) =>
        NativeWindowState.SetMinimizedAsync(client, true, expectedForegroundPid);
}

public static class NativeWindowState
{
    public static int FrontmostProcessId => OperatingSystem.IsMacOS() ? eop_frontmost_pid() : 0;

    public static bool HasAccessibility(bool request = false) =>
        OperatingSystem.IsMacOS() && eop_accessibility_permission(request ? 1 : 0) != 0;

    public static Task<int> SetMinimizedAsync(ClientWindowInfo client, bool minimized, int expectedForegroundPid = 0) =>
        Task.Run(() => eop_set_minimized(client.ProcessId, client.WindowTitle, minimized ? 1 : 0, expectedForegroundPid));

    [DllImport("EveCapture")]
    private static extern int eop_frontmost_pid();
    [DllImport("EveCapture")]
    private static extern int eop_accessibility_permission(int request);
    [DllImport("EveCapture")]
    private static extern int eop_set_minimized(int pid, [MarshalAs(UnmanagedType.LPUTF8Str)] string title, int minimized, int expectedForegroundPid);
}
