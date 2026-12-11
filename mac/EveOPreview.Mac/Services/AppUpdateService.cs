using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace EveOPreview.Mac.Services;

public sealed record AppUpdate(Version Version, string FileName, Uri DownloadUri, long Size, string Sha256);

public interface IAppUpdateService
{
    Task<AppUpdate?> FindUpdateAsync(Version current, CancellationToken cancellationToken = default);
    Task<string> DownloadAsync(AppUpdate update, IProgress<int>? progress = null, CancellationToken cancellationToken = default);
}

public sealed class AppUpdateService : IAppUpdateService
{
    private const string Repository = "ciws/eve-o-preview-macos";
    private const long MaxDownloadSize = 256 * 1024 * 1024;
    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromMinutes(10) };
    private readonly HttpClient _http;
    private readonly string _directory;
    public static Version CurrentVersion => Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 0, 0);

    public AppUpdateService(HttpClient? http = null, string? directory = null)
    {
        _http = http ?? Client;
        _directory = directory ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "EveOPreview.Mac", "Updates");
    }

    public async Task<AppUpdate?> FindUpdateAsync(Version current, CancellationToken cancellationToken = default)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        using var request = new HttpRequestMessage(HttpMethod.Get, $"https://api.github.com/repos/{Repository}/releases/latest");
        request.Headers.UserAgent.ParseAdd("EVE-O-Preview-macOS/" + current.ToString(3));
        request.Headers.Accept.ParseAdd("application/vnd.github+json");
        using var response = await _http.SendAsync(request, timeout.Token);
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();
        var json = await response.Content.ReadAsStringAsync(timeout.Token);
        return ParseRelease(json, current, RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? "arm64" : "x64");
    }

    public static AppUpdate? ParseRelease(string json, Version current, string architecture)
    {
        try { return ParseReleaseCore(json, current, architecture); }
        catch (Exception ex) when (ex is System.Collections.Generic.KeyNotFoundException or InvalidOperationException or FormatException or ArgumentException)
        {
            return null;
        }
    }

    private static AppUpdate? ParseReleaseCore(string json, Version current, string architecture)
    {
        using var document = JsonDocument.Parse(json);
        var release = document.RootElement;
        if (release.GetProperty("draft").GetBoolean() || release.GetProperty("prerelease").GetBoolean()) return null;
        var tag = release.GetProperty("tag_name").GetString() ?? "";
        if (!Version.TryParse(tag.TrimStart('v'), out var version) || version.Build < 0
            || version.Major < 0 || version <= new Version(current.Major, current.Minor, Math.Max(0, current.Build))) return null;
        foreach (var asset in release.GetProperty("assets").EnumerateArray())
        {
            var name = asset.GetProperty("name").GetString() ?? "";
            if (!name.EndsWith($"-{architecture}.dmg", StringComparison.OrdinalIgnoreCase)
                || name != Path.GetFileName(name) || name.Contains('/') || name.Contains('\\')) continue;
            if (asset.GetProperty("state").GetString() != "uploaded") continue;
            var size = asset.GetProperty("size").GetInt64();
            if (size <= 0 || size > MaxDownloadSize) continue;
            var digest = asset.TryGetProperty("digest", out var value) ? value.GetString() : null;
            if (digest is null || !digest.StartsWith("sha256:", StringComparison.Ordinal) || digest.Length != 71
                || !digest[7..].All(Uri.IsHexDigit)) continue;
            if (!Uri.TryCreate(asset.GetProperty("browser_download_url").GetString(), UriKind.Absolute, out var url)
                || url.Scheme != "https" || url.Host != "github.com" || url.Port != 443 || url.UserInfo.Length != 0
                || !url.AbsolutePath.StartsWith($"/{Repository}/releases/download/{Uri.EscapeDataString(tag)}/", StringComparison.Ordinal)
                || url.Query.Length != 0 || url.Fragment.Length != 0) continue;
            return new AppUpdate(version, name, url, size, digest[7..].ToLowerInvariant());
        }
        return null;
    }

    public async Task<string> DownloadAsync(AppUpdate update, IProgress<int>? progress = null, CancellationToken cancellationToken = default)
    {
        // Only metadata validated against the fixed repository is accepted for automatic downloads.
        if (update.Size <= 0 || update.Size > MaxDownloadSize || update.FileName != Path.GetFileName(update.FileName)
            || !update.FileName.EndsWith(".dmg", StringComparison.OrdinalIgnoreCase)
            || update.FileName.Contains('/') || update.FileName.Contains('\\') || update.Sha256.Length != 64
            || !update.Sha256.All(Uri.IsHexDigit) || update.DownloadUri.Scheme != "https"
            || update.DownloadUri.Host != "github.com" || update.DownloadUri.Port != 443
            || update.DownloadUri.UserInfo.Length != 0 || update.DownloadUri.Query.Length != 0 || update.DownloadUri.Fragment.Length != 0
            || !update.DownloadUri.AbsolutePath.StartsWith($"/{Repository}/releases/download/", StringComparison.Ordinal))
            throw new InvalidDataException("Invalid update metadata.");
        var directory = Path.Combine(_directory, update.Version.ToString(3));
        Directory.CreateDirectory(directory);
        var destination = Path.Combine(directory, update.FileName);
        if (File.Exists(destination))
        {
            await using var existing = File.OpenRead(destination);
            var hash = Convert.ToHexString(await SHA256.HashDataAsync(existing, cancellationToken));
            if (existing.Length == update.Size && hash.Equals(update.Sha256, StringComparison.OrdinalIgnoreCase)) return destination;
        }
        var partial = destination + $".{Guid.NewGuid():N}.partial";
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, update.DownloadUri);
            request.Headers.UserAgent.ParseAdd("EVE-O-Preview-macOS/" + CurrentVersion.ToString(3));
            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            response.EnsureSuccessStatusCode();
            await using var source = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var buffer = new byte[64 * 1024];
            long total = 0;
            var lastProgress = -1;
            await using (var output = new FileStream(partial, FileMode.CreateNew, FileAccess.Write, FileShare.None, buffer.Length, true))
            {
                int count;
                while ((count = await source.ReadAsync(buffer, cancellationToken)) > 0)
                {
                    total += count;
                    if (total > update.Size) throw new InvalidDataException("Update is larger than expected.");
                    sha.AppendData(buffer, 0, count);
                    await output.WriteAsync(buffer.AsMemory(0, count), cancellationToken);
                    var percentage = (int)(total * 100 / update.Size);
                    if (percentage != lastProgress) progress?.Report(lastProgress = percentage);
                }
            }
            if (total != update.Size || !Convert.ToHexString(sha.GetHashAndReset()).Equals(update.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Update integrity check failed.");
            File.Move(partial, destination, overwrite: true);
            return destination;
        }
        finally { if (File.Exists(partial)) File.Delete(partial); }
    }
}
