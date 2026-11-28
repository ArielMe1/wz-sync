using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using WzSync.Core;

namespace WzSync.App.Tests;

// The window is never shown: tests build it, raise events and read controls, so no test takes the mouse,
// the keyboard or the focus, and none writes the real Minecraft Launcher profile.
[Collection("WPF windows")]
public sealed class MainWindowTests
{
    private const string Manifest = """
        {"schema":1,"pack":"full","version":"test-v1","minecraft":"1.21.1","loader":"neoforge-21.1.265","managed":["mods/"],"files":[]}
        """;

    [Fact]
    public Task Startup_checks_both_and_review_apply_restore_work_on_an_install() => OnDispatcherAsync(async () =>
    {
        var root = InstalledFolder(out var mod);
        try
        {
            using var downloader = new VerifiedDownloader();
            var session = new SyncSession((_, _) => Task.FromResult(ManifestParser.Parse(Manifest)), downloader);
            var window = new MainWindow(session, new WindowFixture(root));
            try
            {
                await window.CheckEverythingAsync(automatic: false);
                Assert.Equal("1 change", Control<TextBlock>(window, "PackState").Text);
                Assert.Equal("development build", Control<TextBlock>(window, "LauncherState").Text);
                Assert.StartsWith("Checked ", Control<TextBlock>(window, "CheckedText").Text);
                Assert.Equal(Visibility.Visible, Control<StackPanel>(window, "CheckPane").Visibility);
                Assert.True(File.Exists(mod));

                var card = Control<Button>(window, "PackCardButton");
                Assert.Equal("Review changes", card.Content);
                Click(card);
                var primary = Control<Button>(window, "PrimaryButton");
                await WaitUntilAsync(() => Equals(primary.Content, "Approve & update"));
                var grid = Control<DataGrid>(window, "ReviewGrid");
                Assert.Equal("REMOVE", Assert.IsType<ReviewRow>(Assert.Single(grid.Items)).Action);
                Control<CheckBox>(window, "ShowHashes").IsChecked = true;
                Assert.Equal(Visibility.Visible, grid.Columns[^1].Visibility);

                Click(Control<Button>(window, "SecondaryButton"));            // Back changes nothing
                Assert.True(File.Exists(mod));
                Click(card);
                await WaitUntilAsync(() => Equals(primary.Content, "Approve & update"));
                Click(primary);
                await WaitUntilAsync(() => Control<Grid>(window, "PlayPane").Visibility == Visibility.Visible);
                Assert.False(File.Exists(mod));
                Assert.Equal("up to date", Control<TextBlock>(window, "PackState").Text);

                Click(Control<Button>(window, "RestoreButton"));
                await WaitUntilAsync(() => Equals(primary.Content, "Restore backup"));
                Assert.Equal("ADD", Assert.IsType<ReviewRow>(Assert.Single(grid.Items)).Action);
                Click(primary);
                await WaitUntilAsync(() => Control<TextBlock>(window, "StatusHeading").Text == "Backup restored.");
                Assert.Equal("original fixture bytes", File.ReadAllText(mod));
                await window.CheckEverythingAsync(automatic: false);   // let the re-check after restore finish
            }
            finally { window.Close(); }
        }
        finally { Directory.Delete(root, true); }
    });

    [Fact]
    public Task Play_checks_files_then_opens_the_game_with_the_chosen_memory() => OnDispatcherAsync(async () =>
    {
        var root = InstalledFolder(out var mod);
        File.Delete(mod);
        try
        {
            using var downloader = new VerifiedDownloader();
            var session = new SyncSession((_, _) => Task.FromResult(ManifestParser.Parse(Manifest)), downloader);
            int? opened = null;
            var window = new MainWindow(session, new WindowFixture(root, 31, GameOpened: memory => opened = memory));
            try
            {
                await window.CheckEverythingAsync(automatic: false);
                Assert.Equal(Visibility.Visible, Control<Grid>(window, "PlayPane").Visibility);
                var memory = Control<MemoryCard>(window, "PlayMemory");
                Assert.Equal(10, memory.Value);                                // recommended on a 31 GB PC
                memory.MemorySliderControl.Value = 14;
                Assert.Equal(14, Control<MemoryCard>(window, "InstallMemory").Value);
                Click(Control<Button>(window, "PlayButton"));
                await WaitUntilAsync(() => opened != null);
                Assert.Equal(14, opened);
            }
            finally { window.Close(); }
        }
        finally { Directory.Delete(root, true); }
    });

    [Fact]
    public Task Install_is_shown_without_an_install_and_refuses_the_narrow_update_feed() => OnDispatcherAsync(async () =>
    {
        var root = Path.Combine(Path.GetTempPath(), "wz-sync-new-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var downloader = new VerifiedDownloader();
            var narrow = Manifest.Replace("\"managed\":[\"mods/\"]", "\"managed\":[\"mods/a.jar\"]");
            var session = new SyncSession((_, _) => Task.FromResult(ManifestParser.Parse(narrow)), downloader);
            var window = new MainWindow(session, new WindowFixture(root));
            try
            {
                await window.CheckEverythingAsync(automatic: false);
                Assert.Equal(Visibility.Visible, Control<Grid>(window, "InstallPane").Visibility);
                Assert.Equal("not installed yet", Control<TextBlock>(window, "PackState").Text);
                Assert.False(Control<Button>(window, "RestoreButton").IsEnabled);
                var primary = Control<Button>(window, "PrimaryButton");
                Assert.Equal("Install", primary.Content);
                Click(primary);
                await WaitUntilAsync(() => Control<Border>(window, "StatusPane").Visibility == Visibility.Visible);
                Assert.Contains("doesn’t carry the whole pack", Control<TextBlock>(window, "StatusSubtitle").Text);
                Assert.False(Directory.Exists(root));                          // nothing was created
            }
            finally { window.Close(); }
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    });

    [Fact]
    public Task Install_from_a_full_release_creates_the_folder_and_reviews_every_file() => OnDispatcherAsync(async () =>
    {
        var root = Path.Combine(Path.GetTempPath(), "wz-sync-new-" + Guid.NewGuid().ToString("N"));
        try
        {
            var bytes = Encoding.UTF8.GetBytes("fixture mod");
            var sha = Convert.ToHexStringLower(SHA256.HashData(bytes));
            var full = Manifest.Replace("\"files\":[]", $$"""
                "files":[{"path":"mods/wz_fixture.jar","sha256":"{{sha}}","size":{{bytes.Length}},"source":"github",
                "url":"https://github.com/Flinterino/wz-sync/releases/download/test-v1/{{sha}}.jar","page":null,"availability":"download","reason":null}]
                """);
            using var downloader = new VerifiedDownloader();
            var session = new SyncSession((_, _) => Task.FromResult(ManifestParser.Parse(full)), downloader);
            var window = new MainWindow(session, new WindowFixture(root));
            try
            {
                Click(Control<Button>(window, "PrimaryButton"));
                var primary = Control<Button>(window, "PrimaryButton");
                await WaitUntilAsync(() => Equals(primary.Content, "Approve & update"));
                Assert.True(GameInstall.IsInstalled(root));
                Assert.Equal("ADD", Assert.IsType<ReviewRow>(Assert.Single(Control<DataGrid>(window, "ReviewGrid").Items)).Action);
                Assert.Empty(Directory.EnumerateFiles(Path.Combine(root, "mods")));  // nothing downloaded before approval
            }
            finally { window.Close(); }
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    });

    [Fact]
    public Task Automatic_recheck_and_an_unreachable_feed_show_in_the_strip() => OnDispatcherAsync(async () =>
    {
        var root = InstalledFolder(out _);
        try
        {
            using var downloader = new VerifiedDownloader();
            var online = true;
            var session = new SyncSession((_, _) => online
                ? Task.FromResult(ManifestParser.Parse(Manifest))
                : Task.FromException<SyncManifest>(new IOException("Could not reach GitHub to check for updates.")), downloader);
            var window = new MainWindow(session, new WindowFixture(root));
            try
            {
                await window.CheckEverythingAsync(automatic: true);
                Assert.StartsWith("Checked again automatically", Control<TextBlock>(window, "CheckedText").Text);
                Assert.Equal(TimeSpan.FromMinutes(30), MainWindow.RecheckEvery);
                online = false;
                await window.CheckEverythingAsync(automatic: false);
                Assert.Equal("couldn’t check", Control<TextBlock>(window, "PackState").Text);
                Assert.Equal("Check again", Control<Button>(window, "PackCardButton").Content);
                Assert.True(Control<Button>(window, "CheckNowButton").IsEnabled);
            }
            finally { window.Close(); }
        }
        finally { Directory.Delete(root, true); }
    });

    internal static string InstalledFolder(out string mod)
    {
        var root = Path.Combine(Path.GetTempPath(), "wz-sync-install-" + Guid.NewGuid().ToString("N"));
        GameInstall.Prepare(root);
        mod = Path.Combine(root, "mods", "fixture.jar");
        File.WriteAllText(mod, "original fixture bytes");
        return root;
    }

    internal static T Control<T>(Window window, string name) where T : class =>
        Assert.IsType<T>(window.FindName(name));

    private static void Click(Button button)
    {
        Assert.True(button.IsEnabled);
        button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    }

    internal static async Task WaitUntilAsync(Func<bool> condition)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        while (!condition()) await Task.Delay(20, timeout.Token);
    }

    internal static Task OnDispatcherAsync(Func<Task> work)
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            var dispatcher = Dispatcher.CurrentDispatcher;
            _ = dispatcher.InvokeAsync(async () =>
            {
                try
                {
                    await work();
                    completion.TrySetResult();
                }
                catch (Exception error) { completion.TrySetException(error); }
                finally { dispatcher.BeginInvokeShutdown(DispatcherPriority.Background); }
            });
            Dispatcher.Run();
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return completion.Task.WaitAsync(TimeSpan.FromSeconds(30));
    }
}
