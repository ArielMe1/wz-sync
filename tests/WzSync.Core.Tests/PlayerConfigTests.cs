using System.Net;
using System.Security.Cryptography;
using System.Text;
using WzSync.Core;

namespace WzSync.Core.Tests;

/// <summary>A player's own config changes survive pack updates; untouched configs still update (owner, 03.12.2026).</summary>
public sealed class PlayerConfigTests : IDisposable
{
    private const string Clouds = "config/createsky-client.toml";
    private readonly string root = Path.Combine(Path.GetTempPath(), "wzsync-configs-" + Guid.NewGuid().ToString("N"));
    private readonly ProfilePaths paths;
    private readonly VerifiedDownloader downloader;
    private readonly Dictionary<string, byte[]> payloads = [];

    public PlayerConfigTests()
    {
        Directory.CreateDirectory(root);
        paths = new ProfilePaths(root);
        downloader = new VerifiedDownloader(new Handler(request => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent(payloads[request.RequestUri!.Segments.Last()])
        }));
    }

    [Fact]
    public async Task Turning_the_clouds_off_survives_every_later_update_while_other_configs_update()
    {
        await Apply(Release(("a.toml", "a v1"), ("createsky-client.toml", "clouds on")));
        Put(Clouds, "clouds off");   // the player (or the launcher's optional-mods switch) changes it

        // The next release changes both files: the player's stays, the untouched one updates.
        var plan = Release(("a.toml", "a v2"), ("createsky-client.toml", "clouds on, new pack default"));
        Assert.Equal([("config/a.toml", PlanAction.Update), (Clouds, PlanAction.Keep)], plan.Entries.Select(e => (e.Path, e.Action)));
        await Apply(plan);
        Assert.Equal("clouds off", Read(Clouds));
        Assert.Equal("a v2", Read("config/a.toml"));

        // And the one after: still kept, and nothing shows as a change.
        var next = Release(("a.toml", "a v2"), ("createsky-client.toml", "clouds on, newer default"));
        Assert.All(next.Entries, entry => Assert.Equal(PlanAction.Keep, entry.Action));
    }

    [Fact]
    public async Task A_dropped_config_is_removed_only_if_the_player_never_changed_it()
    {
        await Apply(Release(("old.toml", "pack"), ("mine.toml", "pack"), ("a.toml", "a")));
        Put("config/mine.toml", "my edit");
        Put("config/game-made.json", "written by a mod at startup");   // never shipped by the pack
        await Apply(Release(("a.toml", "a")));
        Assert.Null(Read("config/old.toml"));
        Assert.Equal("my edit", Read("config/mine.toml"));
        Assert.Equal("written by a mod at startup", Read("config/game-made.json"));
    }

    [Fact]
    public async Task An_install_from_an_older_launcher_uses_its_last_update_as_the_record()
    {
        await Apply(Release(("a.toml", "a v1"), ("createsky-client.toml", "clouds on")));
        File.Delete(Path.Combine(root, ".wzsync", "installed-configs.json"));   // older launchers didn't write one
        Put(Clouds, "clouds off");
        var plan = Release(("a.toml", "a v2"), ("createsky-client.toml", "clouds on"));
        Assert.Equal([("config/a.toml", PlanAction.Update), (Clouds, PlanAction.Keep)], plan.Entries.Select(e => (e.Path, e.Action)));
    }

    [Fact]
    public async Task Without_any_record_an_update_works_as_before()
    {
        Put(Clouds, "clouds off");
        Put("config/stale.json", "old");
        await Apply(Release(("createsky-client.toml", "clouds on")));
        Assert.Equal("clouds on", Read(Clouds));
        Assert.Null(Read("config/stale.json"));
        Assert.True(File.Exists(Path.Combine(root, ".wzsync", "installed-configs.json")));
    }

    [Fact]
    public async Task After_a_restore_the_restored_configs_update_normally_again()
    {
        await Apply(Release(("a.toml", "a v1")));
        await Apply(Release(("a.toml", "a v2")));
        var engine = new TransactionEngine(paths, downloader);
        await engine.RestoreAsync(engine.PrepareRestoreLast());
        Assert.Equal("a v1", Read("config/a.toml"));
        Assert.Equal(PlanAction.Update, Assert.Single(Release(("a.toml", "a v2")).Entries).Action);
    }

    private SyncPlan Release(params (string Name, string Value)[] configs) =>
        SyncPlanner.Create(paths, new SyncManifest("full", "v1", ["config/"], configs.Select(c => Config("config/" + c.Name, c.Value)).ToArray()));

    private Task Apply(SyncPlan plan) => new TransactionEngine(paths, downloader).ApplyAsync(plan);

    private ManifestFile Config(string path, string value)
    {
        var bytes = Encoding.UTF8.GetBytes(value);
        var hash = Convert.ToHexStringLower(SHA256.HashData(bytes));
        payloads[hash] = bytes;
        return new(path, hash, bytes.Length, "modrinth", new Uri("https://cdn.modrinth.com/" + hash), null, "download", null);
    }

    private void Put(string path, string value)
    {
        var file = Path.Combine(root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, value);
    }

    private string? Read(string path) => File.Exists(Path.Combine(root, path)) ? File.ReadAllText(Path.Combine(root, path)) : null;

    private sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> reply) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) => Task.FromResult(reply(request));
    }

    public void Dispose()
    {
        downloader.Dispose();
        Directory.Delete(root, true);
    }
}
