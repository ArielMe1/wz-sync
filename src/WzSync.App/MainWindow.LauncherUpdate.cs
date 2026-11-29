using System.Diagnostics;
using System.IO;
using System.Windows;
using WzSync.Core;

namespace WzSync.App;

public partial class MainWindow
{
    private enum LauncherCheck { Checking, UpToDate, UpdateReady, Failed, Development }

    private LauncherRelease? launcherUpdate;
    private LauncherCheck launcherState = LauncherCheck.Checking;

    /// <summary>Official builds follow Flinterino/wz-sync; TEST builds (built with -p:WzChannel=test) follow the owner's fork.</summary>
    internal static LauncherChannel Channel => LauncherChannel.FromName(typeof(MainWindow).Assembly
        .GetCustomAttributes(typeof(System.Reflection.AssemblyMetadataAttribute), false)
        .OfType<System.Reflection.AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == "WzSyncChannel")?.Value);

    // Only the published single-file launcher, under its channel's file name, replaces itself. Development builds and
    // test hosts skip the check.
    private static string? RunningLauncher =>
        string.IsNullOrEmpty(typeof(MainWindow).Assembly.Location) && Environment.ProcessPath is { } path &&
        System.IO.Path.GetFileName(path).Equals(Channel.AssetName, StringComparison.OrdinalIgnoreCase) ? path : null;

    private async Task CheckLauncherStateAsync()
    {
        if (fixture != null || RunningLauncher is not { } launcher)
        {
            launcherUpdate = null;
            launcherState = LauncherCheck.Development;
            return;
        }
        try
        {
            var current = await Task.Run(() => ReleaseManifestClient.HashFile(launcher));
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
            // By now the previous launcher process has exited, so its renamed file can be removed.
            LauncherInstaller.CleanUp(launcher);
        }
    }

    private async void LauncherUpdate_Click(object sender, RoutedEventArgs args)
    {
        if (launcherUpdate is not { } release || RunningLauncher is not { } launcher || operation != null) return;
        var answer = MessageBox.Show(this,
            $"Download the launcher from release {release.Tag}, check its SHA-256, and restart?\n\nYour game files are not changed.",
            "Update launcher", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (answer != MessageBoxResult.Yes) return;

        var installed = false;
        await RunOperationAsync(Step.Check, "Updating the launcher", "Downloading the new launcher and checking its SHA-256.", true,
            async token =>
            {
                var staged = LauncherInstaller.StagedPath(launcher);
                LauncherInstaller.CleanUp(launcher);
                await releases.DownloadLauncherAsync(release, staged, token);
                token.ThrowIfCancellationRequested();
                await Task.Run(() => LauncherInstaller.Install(launcher, staged, release.Sha256), CancellationToken.None);
                installed = true;
            });
        if (!installed) return;

        try
        {
            Process.Start(new ProcessStartInfo(launcher) { UseShellExecute = false });
            Application.Current.Shutdown();
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            ShowStatus("Launcher updated.", "Close this window and open Wars & Zombies Sync again.", null,
                null, null, "Back", ShowHome);
        }
    }
}
