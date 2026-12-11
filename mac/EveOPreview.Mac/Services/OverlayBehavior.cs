using System;
using System.Collections.Generic;
using System.Linq;
using EveOPreview.Mac.Models;

namespace EveOPreview.Mac.Services;

public static class OverlayBehavior
{
    public static string ClientKey(ClientWindowInfo client) => !string.IsNullOrWhiteSpace(client.WindowTitle)
        ? client.WindowTitle : $"{client.ProcessName}:{client.WindowId}";

    public static ClientWindowInfo? FindActive(IReadOnlyList<ClientWindowInfo> clients, int foregroundPid) =>
        foregroundPid <= 0 ? null : clients.FirstOrDefault(c => c.ProcessId == foregroundPid);

    public static bool IsVisible(AppSettings settings, ClientWindowInfo client, ClientWindowInfo? active) =>
        !(settings.HidePreviewsWhenClientNotActive && active is null)
        && !(settings.HidePreviewOfActiveClient && IsSame(client, active));

    public static bool IsSame(ClientWindowInfo client, ClientWindowInfo? other) =>
        other is not null && client.ProcessId == other.ProcessId && client.WindowId == other.WindowId;

    public static double ZoomScale(int factor, double width, double height, double availableWidth, double availableHeight) =>
        Math.Max(1, Math.Min(Math.Clamp(factor, 2, 10), Math.Min(availableWidth / width, availableHeight / height)));
}
