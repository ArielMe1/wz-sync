using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using WzSync.Core;

namespace WzSync.Core.Tests;

/// <summary>Launcher self-update on Windows, Linux and macOS: asset names, the two-line bundle checksum, the bundle swap.</summary>
public sealed class LauncherPlatformTests
{
    [Fact]
    public void Windows_asset_names_are_unchanged_so_installed_launchers_keep_updating()
    {
        Assert.Equal("WzSync.App.exe", LauncherChannel.Official.AssetName);
        Assert.Equal("WzSync.App-TEST.exe", LauncherChannel.Test.AssetName);
        Assert.Equal(LauncherChannel.Official, LauncherChannel.Official.For(LauncherTarget.Windows));
        Assert.Equal(ReleaseManifestClient.LauncherName, LauncherChannel.Official.AssetName);
    }

    [Fact]
    public void Each_platform_has_its_own_asset_in_each_channel()
    {
        Assert.Equal(["WzSync.App.exe", "WzSync.App-linux-x64", "WzSync.App-macos-arm64.zip", "WzSync.App-macos-x64.zip"],
            LauncherChannel.Official.AllTargets.Select(channel => channel.AssetName));
        Assert.Equal(["WzSync.App-TEST.exe", "WzSync.App-TEST-linux-x64", "WzSync.App-TEST-macos-arm64.zip", "WzSync.App-TEST-macos-x64.zip"],
            LauncherChannel.Test.AllTargets.Select(channel => channel.AssetName));
        Assert.True(LauncherChannel.Official.For(LauncherTarget.MacArm64).IsBundle);
        Assert.False(LauncherChannel.Official.For(LauncherTarget.LinuxX64).IsBundle);
        Assert.Equal("test", LauncherChannel.Test.For(LauncherTarget.LinuxX64).Name);
    }

    [Fact]
    public void A_bundle_checksum_names_the_zip_and_the_program_inside()
    {
        var zip = new string('a', 64);
        var program = new string('b', 64);
        var text = $"{zip}  WzSync.App-macos-arm64.zip\n{program}  WzSync.App\n";
        Assert.Equal((zip, program), ReleaseManifestClient.ParseBundleChecksum(Encoding.ASCII.GetBytes(text), "WzSync.App-macos-arm64.zip"));
        Assert.Throws<InvalidDataException>(() =>
            ReleaseManifestClient.ParseBundleChecksum(Encoding.ASCII.GetBytes($"{zip}  WzSync.App-macos-arm64.zip\n"), "WzSync.App-macos-arm64.zip"));
        Assert.Throws<InvalidDataException>(() =>
            ReleaseManifestClient.ParseBundleChecksum(Encoding.ASCII.GetBytes(text), "WzSync.App-macos-x64.zip"));
    }

    [Fact]
    public void A_verified_bundle_replaces_the_running_one_and_a_bad_one_changes_nothing()
    {
        var root = Directory.CreateTempSubdirectory("wz-bundle-").FullName;
        try
        {
            var bundle = Path.Combine(root, "Wars & Zombies Sync.app");
            var oldProgram = Path.Combine(bundle, "Contents", "MacOS", "WzSync.App");
            Directory.CreateDirectory(Path.GetDirectoryName(oldProgram)!);
            File.WriteAllText(oldProgram, "old launcher");

            var newProgram = Encoding.UTF8.GetBytes("new launcher");
            var zip = LauncherInstaller.DownloadPath(bundle);
            using (var archive = ZipFile.Open(zip, ZipArchiveMode.Create))
            {
                using (var entry = archive.CreateEntry("Wars & Zombies Sync.app/Contents/MacOS/WzSync.App").Open()) entry.Write(newProgram);
                using (var plist = archive.CreateEntry("Wars & Zombies Sync.app/Contents/Info.plist").Open()) plist.Write("<plist/>"u8);
            }
            var release = new LauncherRelease("2026.11.30-lite.1", ReleaseManifestClient.HashFile(zip))
            {
                Channel = LauncherChannel.Official.For(LauncherTarget.MacArm64),
                ExecutableSha256 = Convert.ToHexStringLower(SHA256.HashData(newProgram))
            };

            // A program that doesn't match its checksum: the running bundle stays.
            var wrong = release with { ExecutableSha256 = new string('0', 64) };
            Assert.Throws<InvalidDataException>(() => LauncherInstaller.InstallBundle(bundle, zip, wrong));
            Assert.Equal("old launcher", File.ReadAllText(oldProgram));
            Assert.False(Directory.Exists(LauncherInstaller.StagedPath(bundle)));

            LauncherInstaller.InstallBundle(bundle, zip, release);
            Assert.Equal("new launcher", File.ReadAllText(oldProgram));
            Assert.True(File.Exists(Path.Combine(bundle, "Contents", "Info.plist")));
            Assert.Equal("old launcher", File.ReadAllText(Path.Combine(LauncherInstaller.PreviousPath(bundle), "Contents", "MacOS", "WzSync.App")));
            LauncherInstaller.CleanUp(bundle);
            Assert.False(Directory.Exists(LauncherInstaller.PreviousPath(bundle)));
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void A_renamed_bundle_still_updates_and_a_second_top_folder_is_refused()
    {
        var root = Directory.CreateTempSubdirectory("wz-bundle-").FullName;
        try
        {
            var bundle = Path.Combine(root, "My W&Z.app");   // the player renamed the app
            var program = Path.Combine(bundle, "Contents", "MacOS", "WzSync.App");
            Directory.CreateDirectory(Path.GetDirectoryName(program)!);
            File.WriteAllText(program, "old launcher");
            var newProgram = Encoding.UTF8.GetBytes("new launcher");
            LauncherRelease Zip(params string[] extraEntries)
            {
                var zip = LauncherInstaller.DownloadPath(bundle);
                File.Delete(zip);
                using (var archive = ZipFile.Open(zip, ZipArchiveMode.Create))
                {
                    using (var entry = archive.CreateEntry("Wars & Zombies Sync.app/Contents/MacOS/WzSync.App").Open()) entry.Write(newProgram);
                    foreach (var extra in extraEntries) using (var entry = archive.CreateEntry(extra).Open()) entry.Write("x"u8);
                }
                return new LauncherRelease("2026.11.30-lite.1", ReleaseManifestClient.HashFile(zip))
                {
                    Channel = LauncherChannel.Official.For(LauncherTarget.MacArm64),
                    ExecutableSha256 = Convert.ToHexStringLower(SHA256.HashData(newProgram))
                };
            }

            var twoBundles = Zip("Other.app/Contents/MacOS/WzSync.App");
            Assert.Throws<InvalidDataException>(() => LauncherInstaller.InstallBundle(bundle, LauncherInstaller.DownloadPath(bundle), twoBundles));
            Assert.Equal("old launcher", File.ReadAllText(program));

            LauncherInstaller.InstallBundle(bundle, LauncherInstaller.DownloadPath(bundle), Zip());
            Assert.Equal("new launcher", File.ReadAllText(program));
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void A_zip_entry_outside_the_bundle_is_refused()
    {
        var root = Directory.CreateTempSubdirectory("wz-bundle-").FullName;
        try
        {
            var bundle = Path.Combine(root, "Wars & Zombies Sync.app");
            Directory.CreateDirectory(Path.Combine(bundle, "Contents", "MacOS"));
            var zip = LauncherInstaller.DownloadPath(bundle);
            using (var archive = ZipFile.Open(zip, ZipArchiveMode.Create))
            using (var entry = archive.CreateEntry("Wars & Zombies Sync.app/../escape.txt").Open()) entry.Write("x"u8);
            var release = new LauncherRelease("2026.11.30-lite.1", ReleaseManifestClient.HashFile(zip))
            {
                Channel = LauncherChannel.Official.For(LauncherTarget.MacArm64), ExecutableSha256 = new string('0', 64)
            };
            Assert.Throws<InvalidDataException>(() => LauncherInstaller.InstallBundle(bundle, zip, release));
            Assert.False(File.Exists(Path.Combine(root, "escape.txt")));
        }
        finally { Directory.Delete(root, true); }
    }
}
