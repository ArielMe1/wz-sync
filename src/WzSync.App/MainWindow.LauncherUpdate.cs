using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Interactivity;
using WzSync.Core;

namespace WzSync.App;

public partial class MainWindow
{
    private enum LauncherCheck { Checking, UpToDate, UpdateReady, Failed, Development }

    private LauncherRelease? launcherUpdate;
    private LauncherCheck launcherState = LauncherCheck.Checking;

    /// <summary>
    /// Official builds follow Flinterino/wz-sync; TEST builds (built with -p:WzChannel=test) follow the owner's fork. Each
    /// platform reads its own asset: WzSync.App.exe on Windows (unchanged), WzSync.App-linux-x64, WzSync.App-macos-*.zip.
    /// </summary>
    internal static LauncherChannel Channel => LauncherChannel.FromName(typeof(MainWindow).Assembly
        .GetCustomAttributes(typeof(System.Reflection.AssemblyMetadataAttribute), false)
        .OfType<System.Reflection.AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == "WzSyncChannel")?.Value)
        .For(CurrentTarget);

    internal static LauncherTarget CurrentTarget =>
        OperatingSystem.IsWindows() ? LauncherTarget.Windows :
        OperatingSystem.IsMacOS() ? (RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? LauncherTarget.MacArm64 : LauncherTarget.MacX64) :
        LauncherTarget.LinuxX64;

    /// <summary>What self-update replaces and what it hashes to compare with the release.</summary>
    private sealed record RunningBuild(string Replace, string Program);

    // Only the published single-file launcher replaces itself: on Windows and Linux under its channel's file name, on
    // macOS from inside its app bundle. Development builds and test hosts skip the check.
    private static RunningBuild? Running
    {
        get
        {
            if (!string.IsNullOrEmpty(typeof(MainWindow).Assembly.Location) || Environment.ProcessPath is not { } path) return null;
            var channel = Channel;
            if (!channel.IsBundle)
                return Path.GetFileName(path).Equals(channel.AssetName,
                    OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)
                    ? new RunningBuild(path, path) : null;
            // …/Wars & Zombies Sync.app/Contents/MacOS/WzSync.App
            var macOs = Path.GetDirectoryName(path);
            var contents = macOs == null ? null : Path.GetDirectoryName(macOs);
            var bundle = contents == null ? null : Path.GetDirectoryName(contents);
            return Path.GetFileName(path) == ReleaseManifestClient.BundleExecutable && Path.GetFileName(macOs) == "MacOS" &&
                   Path.GetFileName(contents) == "Contents" && bundle != null && bundle.EndsWith(".app", StringComparison.Ordinal)
                ? new RunningBuild(bundle, path) : null;
        }
    }

    private async Task CheckLauncherStateAsync()
    {
        if (fixture != null || Running is not { } running)
        {
            launcherUpdate = null;
            launcherState = LauncherCheck.Development;
            return;
        }
        try
        {
            var current = await Task.Run(() => ReleaseManifestClient.HashFile(running.Program));
            launcherUpdate = await releases.CheckLauncherAsync(current, default, Channel);
            launcherState = launcherUpdate == null ? LauncherCheck.UpToDate : LauncherCheck.UpdateReady;
        }
        catch (Exception ex) when (IsExpected(ex))
        {
            launcherUpdate = null;
            launcherState = LauncherCheck.Failed;
        }
        finally
        {
            // By now the previous launcher process has exited, so its renamed file (or bundle) can be removed.
            LauncherInstaller.CleanUp(running.Replace);
        }
    }

    private async void LauncherUpdate_Click(object? sender, RoutedEventArgs args)
    {
        if (launcherUpdate is not { } release || Running is not { } running || operation != null) return;
        if (!await Dialogs.AskAsync(this, "Update launcher",
                $"Download the launcher from release {release.Tag}, check its SHA-256, and restart?\n\nYour game files are not changed."))
            return;

        var installed = false;
        await RunOperationAsync(Step.Check, "Updating the launcher", "Downloading the new launcher and checking its SHA-256.", true,
            async token =>
            {
                var target = running.Replace;
                LauncherInstaller.CleanUp(target);
                if (release.Channel.IsBundle)
                {
                    var zip = LauncherInstaller.DownloadPath(target);
                    await releases.DownloadLauncherAsync(release, zip, token);
                    token.ThrowIfCancellationRequested();
                    await Task.Run(() => LauncherInstaller.InstallBundle(target, zip, release), CancellationToken.None);
                }
                else
                {
                    var staged = LauncherInstaller.StagedPath(target);
                    await releases.DownloadLauncherAsync(release, staged, token);
                    token.ThrowIfCancellationRequested();
                    await Task.Run(() => LauncherInstaller.Install(target, staged, release.Sha256), CancellationToken.None);
                }
                installed = true;
            });
        if (!installed) return;

        try
        {
            // A new macOS bundle is started through open, as Finder would; the others run the new file directly.
            var start = release.Channel.IsBundle ? new ProcessStartInfo("/usr/bin/open") : new ProcessStartInfo(running.Replace);
            if (release.Channel.IsBundle) { start.ArgumentList.Add("-n"); start.ArgumentList.Add(running.Replace); }
            start.UseShellExecute = false;
            using (Process.Start(start)) { }
            (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.Shutdown();
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            ShowStatus("Launcher updated.", "Close this window and open Wars & Zombies Sync again.", null,
                null, null, "Back", ShowHome);
        }
    }
}
