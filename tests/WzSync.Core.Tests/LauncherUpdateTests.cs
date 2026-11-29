using System.Net;
using System.Security.Cryptography;
using System.Text;
using WzSync.Core;

namespace WzSync.Core.Tests;

public sealed class LauncherUpdateTests : IDisposable
{
    private const string Releases = "https://github.com/Flinterino/wz-sync/releases/";
    private const string Exe = "WzSync.App.exe";
    private static readonly byte[] NewLauncher = Encoding.ASCII.GetBytes("new launcher bytes");
    private static readonly string NewHash = Convert.ToHexStringLower(SHA256.HashData(NewLauncher));
    private readonly string root = Directory.CreateTempSubdirectory("wzsync-launcher-").FullName;

    public void Dispose() => Directory.Delete(root, true);

    [Fact]
    public async Task Reports_a_launcher_that_differs_from_the_running_one()
    {
        using var handler = new Handler(uri => uri.AbsoluteUri switch
        {
            Releases + "latest/download/" + Exe + ".sha256" => Redirect(Releases + "download/v7/" + Exe + ".sha256"),
            Releases + "download/v7/" + Exe + ".sha256" => Redirect("https://release-assets.githubusercontent.com/x?sig=1"),
            "https://release-assets.githubusercontent.com/x?sig=1" => Body(Encoding.ASCII.GetBytes(NewHash + "  " + Exe + "\n")),
            _ => throw new InvalidOperationException("Unexpected request.")
        });
        using var client = new ReleaseManifestClient(handler);
        Assert.Equal(new LauncherRelease("v7", NewHash), await client.CheckLauncherAsync(new string('0', 64)));
        Assert.Null(await client.CheckLauncherAsync(NewHash.ToUpperInvariant()));
    }

    private const string Fork = "https://github.com/ArielMe1/wz-sync/releases/";
    private const string TestExe = "WzSync.App-TEST.exe";

    [Fact]
    public async Task Test_channel_reads_and_downloads_only_from_the_fork_under_the_test_name()
    {
        using var handler = new Handler(uri => uri.AbsoluteUri switch
        {
            Fork + "latest/download/" + TestExe + ".sha256" => Redirect(Fork + "download/launcher-test-3/" + TestExe + ".sha256"),
            Fork + "download/launcher-test-3/" + TestExe + ".sha256" => Body(Encoding.ASCII.GetBytes(NewHash + "  " + TestExe + "\n")),
            Fork + "download/launcher-test-3/" + TestExe => Redirect("https://release-assets.githubusercontent.com/t?sig=1"),
            "https://release-assets.githubusercontent.com/t?sig=1" => Body(NewLauncher),
            _ => throw new InvalidOperationException("Unexpected request.")
        });
        using var client = new ReleaseManifestClient(handler);
        var release = await client.CheckLauncherAsync(new string('0', 64), default, LauncherChannel.Test);
        Assert.NotNull(release);
        Assert.Equal(("launcher-test-3", NewHash, LauncherChannel.Test), (release!.Tag, release.Sha256, release.Channel));
        var staged = Path.Combine(root, TestExe + ".new");
        await client.DownloadLauncherAsync(release, staged);
        Assert.Equal(NewLauncher, File.ReadAllBytes(staged));
    }

    [Theory]
    [InlineData("official", "https://github.com/ArielMe1/wz-sync/releases/download/v1/WzSync.App.exe.sha256")]
    [InlineData("test", "https://github.com/Flinterino/wz-sync/releases/download/v1/WzSync.App-TEST.exe.sha256")]
    [InlineData("test", "https://github.com/ArielMe1/wz-sync/releases/download/v1/WzSync.App.exe.sha256")]
    public async Task Channels_never_cross_repositories_or_asset_names(string channel, string target)
    {
        using var handler = new Handler(_ => Redirect(target));
        using var client = new ReleaseManifestClient(handler);
        await Assert.ThrowsAsync<InvalidDataException>(() =>
            client.CheckLauncherAsync(NewHash, default, LauncherChannel.FromName(channel)));
        Assert.Single(handler.Requests);
    }

    [Fact]
    public void Unknown_channel_names_fall_back_to_official()
    {
        Assert.Same(LauncherChannel.Official, LauncherChannel.FromName(null));
        Assert.Same(LauncherChannel.Official, LauncherChannel.FromName("anything-else"));
        Assert.Throws<InvalidDataException>(() => ReleaseManifestClient.ParseLauncherChecksum(
            Encoding.ASCII.GetBytes(NewHash + "  " + Exe + "\n"), TestExe));
    }

    [Theory]
    [InlineData("https://github.com/other/project/releases/download/v1/WzSync.App.exe.sha256")]
    [InlineData("https://github.com/Flinterino/wz-sync/releases/download/v1/manifest-full.json.sha256")]
    [InlineData("https://release-assets.githubusercontent.com/untagged")]
    [InlineData("http://github.com/Flinterino/wz-sync/releases/download/v1/WzSync.App.exe.sha256")]
    public async Task Refuses_checksum_redirects_outside_the_release_route(string target)
    {
        using var handler = new Handler(_ => Redirect(target));
        using var client = new ReleaseManifestClient(handler);
        await Assert.ThrowsAsync<InvalidDataException>(() => client.CheckLauncherAsync(NewHash));
        Assert.Single(handler.Requests);
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc  WzSync.App.exe\n")]
    [InlineData("{0}  Other.exe\n")]
    [InlineData("{0} WzSync.App.exe\n")]
    [InlineData("{0}  WzSync.App.exe\n\n")]
    public void Rejects_malformed_checksums(string format)
    {
        var text = string.Format(format, NewHash);
        Assert.Throws<InvalidDataException>(() => ReleaseManifestClient.ParseLauncherChecksum(Encoding.ASCII.GetBytes(text)));
    }

    [Fact]
    public async Task Downloads_and_verifies_the_launcher_from_the_exact_tag()
    {
        using var handler = new Handler(uri => uri.AbsoluteUri switch
        {
            Releases + "download/v7/" + Exe => Redirect("https://objects.githubusercontent.com/launcher"),
            "https://objects.githubusercontent.com/launcher" => Body(NewLauncher),
            _ => throw new InvalidOperationException("Unexpected request.")
        });
        using var client = new ReleaseManifestClient(handler);
        var staged = Path.Combine(root, Exe + ".new");
        await client.DownloadLauncherAsync(new LauncherRelease("v7", NewHash), staged);
        Assert.Equal(NewLauncher, File.ReadAllBytes(staged));
    }

    [Fact]
    public async Task Deletes_a_download_that_fails_its_checksum()
    {
        using var handler = new Handler(_ => Body(Encoding.ASCII.GetBytes("tampered")));
        using var client = new ReleaseManifestClient(handler);
        var staged = Path.Combine(root, Exe + ".new");
        await Assert.ThrowsAsync<InvalidDataException>(() => client.DownloadLauncherAsync(new LauncherRelease("v7", NewHash), staged));
        Assert.False(File.Exists(staged));
    }

    [Fact]
    public async Task Leaves_an_existing_file_untouched()
    {
        using var handler = new Handler(_ => Body(NewLauncher));
        using var client = new ReleaseManifestClient(handler);
        var staged = Path.Combine(root, Exe + ".new");
        File.WriteAllText(staged, "keep");
        await Assert.ThrowsAsync<IOException>(() => client.DownloadLauncherAsync(new LauncherRelease("v7", NewHash), staged));
        Assert.Equal("keep", File.ReadAllText(staged));
    }

    [Fact]
    public async Task Refuses_a_download_redirect_off_the_release_route()
    {
        using var handler = new Handler(_ => Redirect("https://cdn.modrinth.com/WzSync.App.exe"));
        using var client = new ReleaseManifestClient(handler);
        var staged = Path.Combine(root, Exe + ".new");
        await Assert.ThrowsAsync<InvalidDataException>(() => client.DownloadLauncherAsync(new LauncherRelease("v7", NewHash), staged));
        Assert.Single(handler.Requests);
        Assert.False(File.Exists(staged));
    }

    [Theory]
    [InlineData("../v7", "0000000000000000000000000000000000000000000000000000000000000000")]
    [InlineData("v7", "not-a-hash")]
    public async Task Rejects_invalid_release_identity(string tag, string sha)
    {
        using var handler = new Handler(_ => throw new InvalidOperationException("No request expected."));
        using var client = new ReleaseManifestClient(handler);
        await Assert.ThrowsAsync<InvalidDataException>(() =>
            client.DownloadLauncherAsync(new LauncherRelease(tag, sha), Path.Combine(root, "x")));
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public void Install_swaps_the_launcher_and_cleanup_removes_leftovers()
    {
        var launcher = Path.Combine(root, Exe);
        File.WriteAllText(launcher, "old");
        File.WriteAllBytes(LauncherInstaller.StagedPath(launcher), NewLauncher);

        LauncherInstaller.Install(launcher, LauncherInstaller.StagedPath(launcher), NewHash);
        Assert.Equal(NewLauncher, File.ReadAllBytes(launcher));
        Assert.Equal("old", File.ReadAllText(LauncherInstaller.PreviousPath(launcher)));
        Assert.False(File.Exists(LauncherInstaller.StagedPath(launcher)));

        LauncherInstaller.CleanUp(launcher);
        Assert.False(File.Exists(LauncherInstaller.PreviousPath(launcher)));
        Assert.True(File.Exists(launcher));
    }

    [Fact]
    public void Install_refuses_a_changed_staged_file()
    {
        var launcher = Path.Combine(root, Exe);
        File.WriteAllText(launcher, "old");
        File.WriteAllText(LauncherInstaller.StagedPath(launcher), "changed after download");
        Assert.Throws<InvalidDataException>(() => LauncherInstaller.Install(launcher, LauncherInstaller.StagedPath(launcher), NewHash));
        Assert.Equal("old", File.ReadAllText(launcher));
        Assert.False(File.Exists(LauncherInstaller.PreviousPath(launcher)));
    }

    private static HttpResponseMessage Body(byte[] bytes) => new(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };

    private static HttpResponseMessage Redirect(string url)
    {
        var response = new HttpResponseMessage(HttpStatusCode.Found);
        response.Headers.Location = new Uri(url, UriKind.RelativeOrAbsolute);
        return response;
    }

    private sealed class Handler(Func<Uri, HttpResponseMessage> respond) : HttpMessageHandler
    {
        internal List<Uri> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request.RequestUri!);
            return Task.FromResult(respond(request.RequestUri!));
        }
    }
}
