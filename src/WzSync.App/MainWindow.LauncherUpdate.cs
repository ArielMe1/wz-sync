using System.Diagnostics;
using System.IO;
using System.Windows;
using WzSync.Core;

namespace WzSync.App;

public partial class MainWindow
{
    private LauncherRelease? launcherUpdate;

    // Only the published single-file launcher replaces itself. Development builds and test hosts skip the check.
    private static string? RunningLauncher =>
        string.IsNullOrEmpty(typeof(MainWindow).Assembly.Location) && Environment.ProcessPath is { } path &&
        Path.GetFileName(path).Equals(ReleaseManifestClient.LauncherName, StringComparison.OrdinalIgnoreCase) ? path : null;

    private async Task CheckLauncherAsync()
    {
        if (RunningLauncher is not { } launcher) return;
        try
        {
            var current = await Task.Run(() => ReleaseManifestClient.HashFile(launcher));
            launcherUpdate = await releases.CheckLauncherAsync(current);
        }
        catch (Exception ex) when (IsExpected(ex))
        {
            launcherUpdate = null;
        }
        finally
        {
            // By now the previous launcher process has exited, so its renamed file can be removed.
            LauncherInstaller.CleanUp(launcher);
        }
        LauncherUpdateButton.Visibility = launcherUpdate == null ? Visibility.Collapsed : Visibility.Visible;
        LauncherUpdateButton.ToolTip = launcherUpdate == null ? null : $"A new launcher is in release {launcherUpdate.Tag}.";
    }

    private async void LauncherUpdate_Click(object sender, RoutedEventArgs args)
    {
        if (launcherUpdate is not { } release || RunningLauncher is not { } launcher || operation != null) return;
        var answer = MessageBox.Show(this,
            $"Download the launcher from release {release.Tag}, check its SHA-256, and restart?\n\nYour profile files are not changed.",
            "Update launcher", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (answer != MessageBoxResult.Yes) return;

        var installed = false;
        await RunOperationAsync("Updating the launcher", "Downloading the new launcher and checking its SHA-256.", true,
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

        LauncherUpdateButton.Visibility = Visibility.Collapsed;
        try
        {
            Process.Start(new ProcessStartInfo(launcher) { UseShellExecute = false });
            Application.Current.Shutdown();
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            ShowStatus("Launcher updated.", "Close this window and open Wars & Zombies Sync again.", null,
                null, null, "Back", ShowSetup);
        }
    }
}
