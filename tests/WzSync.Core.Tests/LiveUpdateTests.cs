using WzSync.Core;

namespace WzSync.Core.Tests;

/// <summary>
/// Updates a real install from one published release to the latest one with the launcher's own Core code. Runs only when
/// WZ_LIVE_UPDATE_FROM names the older release tag (with WZ_LIVE_INSTALL = "test" or "official" for the channel); it
/// downloads both packs. No game, no window, no input.
/// </summary>
public sealed class LiveUpdateTests
{
    [Fact]
    public async Task An_install_of_an_older_release_updates_to_the_latest_and_keeps_the_players_options()
    {
        if (Environment.GetEnvironmentVariable("WZ_LIVE_UPDATE_FROM") is not { Length: > 0 } from) return;
        var channel = LauncherChannel.FromName(Environment.GetEnvironmentVariable("WZ_LIVE_INSTALL"));
        var repository = channel == LauncherChannel.Test ? "ArielMe1/wz-sync" : "Flinterino/wz-sync";
        using var http = new HttpClient();
        var url = $"https://github.com/{repository}/releases/download/{from}/manifest-lite.json";
        var manifestBytes = await http.GetByteArrayAsync(url);
        var checksumBytes = await http.GetByteArrayAsync(url + ".sha256");
        var old = ReleaseManifestClient.VerifyManifest(manifestBytes, checksumBytes, PackChoice.Lite, from, channel);

        var root = Directory.CreateTempSubdirectory("wzsync-live-update-").FullName;
        try
        {
            var profile = new ProfilePaths(root);
            using var downloader = new VerifiedDownloader(channel);
            await new TransactionEngine(profile, downloader).ApplyAsync(SyncPlanner.Create(profile, old));
            File.WriteAllText(Path.Combine(root, "options.txt"), "my own keybinds");

            using var releases = new ReleaseManifestClient(channel);
            var latest = await releases.FetchAsync(PackChoice.Lite);
            Assert.NotEqual(from, latest.Version);
            var update = SyncPlanner.Create(profile, latest);
            Assert.Contains(update.Entries, entry => entry.Action != PlanAction.Keep);
            await new TransactionEngine(profile, downloader).ApplyAsync(update);

            Assert.All(SyncPlanner.Create(profile, latest).Entries, entry => Assert.Equal(PlanAction.Keep, entry.Action));
            Assert.Equal("my own keybinds", File.ReadAllText(Path.Combine(root, "options.txt")));
            Console.WriteLine($"{from} -> {latest.Version}: " + string.Join(", ", update.Entries.GroupBy(e => e.Action).Select(g => $"{g.Key} {g.Count()}")));
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }
}
