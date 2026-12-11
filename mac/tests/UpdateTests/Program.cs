using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using EveOPreview.Mac.Services;

var current = new Version(0, 2, 4);
var data = Encoding.UTF8.GetBytes("test update data, not an executable");
var hash = Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();
const string name = "eve-o-preview-macos-v0.3.0-arm64.dmg";
const string url = "https://github.com/ciws/eve-o-preview-macos/releases/download/v0.3.0/" + name;
var checks = 0;
void Check(bool value, string message) { if (!value) throw new Exception(message); checks++; }
string Release(string tag = "v0.3.0", bool prerelease = false, bool draft = false, string digest = "", string download = url, string state = "uploaded", long? size = null) =>
    JsonSerializer.Serialize(new
    {
        tag_name = tag, prerelease, draft,
        assets = new[] { new { name, state, size = size ?? data.Length, digest = digest == "" ? "sha256:" + hash : digest, browser_download_url = download } }
    });
Check(AppUpdateService.ParseRelease(Release(), current, "arm64")?.Version == new Version(0, 3, 0), "New ARM release");
Check(AppUpdateService.ParseRelease(Release(), current, "x64") is null, "Architecture mismatch");
Check(AppUpdateService.ParseRelease(Release(), new Version(0, 3, 0, 0), "arm64") is null, "Same version does not downgrade");
Check(AppUpdateService.ParseRelease(Release(), new Version(1, 0, 0), "arm64") is null, "Older release ignored");
Check(AppUpdateService.ParseRelease(Release(prerelease: true), current, "arm64") is null, "Prereleases ignored");
Check(AppUpdateService.ParseRelease(Release(draft: true), current, "arm64") is null, "Drafts ignored");
Check(AppUpdateService.ParseRelease(Release(tag: "v0.3.0-beta"), current, "arm64") is null, "Invalid version ignored");
Check(AppUpdateService.ParseRelease(Release(digest: "sha256:invalid"), current, "arm64") is null, "Invalid digest ignored");
Check(AppUpdateService.ParseRelease(Release(download: "https://evil.example/file.dmg"), current, "arm64") is null, "External asset rejected");
Check(AppUpdateService.ParseRelease(Release(download: url.Replace("https:", "http:")), current, "arm64") is null, "HTTP rejected");
Check(AppUpdateService.ParseRelease(Release(state: "new"), current, "arm64") is null, "Incomplete upload ignored");
Check(AppUpdateService.ParseRelease(Release(size: 999999999), current, "arm64") is null, "Oversized asset ignored");
Check(AppUpdateService.ParseRelease("{}", current, "arm64") is null, "Missing fields rejected safely");
Check(AppUpdateService.ParseRelease("[]", current, "arm64") is null, "Wrong JSON shape rejected safely");

var directory = Path.Combine(Path.GetTempPath(), "eve-update-tests-" + Guid.NewGuid().ToString("N"));
try
{
    var handler = new FakeHttp(data, Release());
    using var http = new HttpClient(handler);
    var service = new AppUpdateService(http, directory);
    var update = await service.FindUpdateAsync(current) ?? throw new Exception("Missing update");
    var path = await service.DownloadAsync(update);
    Check(File.ReadAllBytes(path).SequenceEqual(data), "Verified download published");
    var requests = handler.Downloads;
    await service.DownloadAsync(update);
    Check(handler.Downloads == requests, "Verified cache reused");
    try { await service.DownloadAsync(update with { Sha256 = new string('0', 64) }); throw new Exception("Accepted bad checksum"); }
    catch (InvalidDataException) { checks++; }
    Check(File.ReadAllBytes(path).SequenceEqual(data), "Failed update does not replace verified cache");
    Check(!Directory.EnumerateFiles(directory, "*.partial", SearchOption.AllDirectories).Any(), "Failed partial file removed");
    try { await service.DownloadAsync(update with { Size = 1 }); throw new Exception("Accepted oversized response"); }
    catch (InvalidDataException) { checks++; }
    try { await service.DownloadAsync(update with { FileName = "../escape.dmg" }); throw new Exception("Accepted path traversal"); }
    catch (InvalidDataException) { checks++; }
    using var cts = new CancellationTokenSource();
    cts.Cancel();
    try { await service.DownloadAsync(update, cancellationToken: cts.Token); throw new Exception("Ignored cancellation"); }
    catch (OperationCanceledException) { checks++; }
}
finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
Console.WriteLine($"PASS: {checks} release parsing, architecture, verified download, cache and failure checks.");

sealed class FakeHttp(byte[] payload, string release) : HttpMessageHandler
{
    public int Downloads;
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (request.RequestUri!.Host == "api.github.com")
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(release) });
        Downloads++;
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(payload) });
    }
}
