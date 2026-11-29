using WzSync.Core;

namespace WzSync.Core.Tests;

/// <summary>
/// Installs the real latest release into an empty temporary folder with the launcher's own Core code: every file is
/// downloaded from its manifest source and checked against its size and SHA-256. Runs only when WZ_LIVE_INSTALL is set
/// to "test" (the owner's fork, what TEST launchers read) or "official"; it downloads the whole pack (~550 MB).
/// No game, no window, no input.
/// </summary>
public sealed class LiveInstallTests
{
    [Fact]
    public async Task Latest_release_installs_from_scratch_and_then_reports_no_changes()
    {
        if (Environment.GetEnvironmentVariable("WZ_LIVE_INSTALL") is not { Length: > 0 } channelName) return;
        var channel = LauncherChannel.FromName(channelName);
        using var releases = new ReleaseManifestClient(channel);
        var manifest = await releases.FetchAsync(PackChoice.Lite);
        Assert.Contains("mods/", manifest.Managed);
        Assert.All(manifest.Files, file => Assert.Equal("download", file.Availability));

        var root = Directory.CreateTempSubdirectory("wzsync-live-install-").FullName;
        try
        {
            var profile = new ProfilePaths(root);
            using var downloader = new VerifiedDownloader(channel);
            await new TransactionEngine(profile, downloader).ApplyAsync(SyncPlanner.Create(profile, manifest));

            var again = SyncPlanner.Create(profile, manifest);
            Assert.All(again.Entries, entry => Assert.Equal(PlanAction.Keep, entry.Action));
            Assert.Equal(manifest.Files.Length, Directory.GetFiles(Path.Combine(root, "mods"), "*.jar").Length +
                manifest.Files.Count(file => !file.Path.StartsWith("mods/", StringComparison.Ordinal)));
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }
}
