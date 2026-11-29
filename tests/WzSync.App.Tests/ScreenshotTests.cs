using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using WzSync.Core;
using static WzSync.App.Tests.MainWindowTests;

namespace WzSync.App.Tests;

// Renders the real window offscreen to PNG for the design review. It never shows a window, so it cannot take the
// mouse, the keyboard or the focus. Runs only when WZ_SCREENSHOTS (output folder) and WZ_LIVE_MANIFEST (a real
// release manifest) are set; otherwise it does nothing.
[Collection("WPF windows")]
public sealed class ScreenshotTests
{
    private const int Width = 960, Height = 560;

    [Fact]
    public Task Render_the_built_screens() => OnDispatcherAsync(async () =>
    {
        var output = Environment.GetEnvironmentVariable("WZ_SCREENSHOTS");
        var manifestPath = Environment.GetEnvironmentVariable("WZ_LIVE_MANIFEST");
        if (string.IsNullOrEmpty(output) || string.IsNullOrEmpty(manifestPath)) return;
        Directory.CreateDirectory(output);
        var live = ManifestParser.Parse(File.ReadAllText(manifestPath));
        using var downloader = new VerifiedDownloader();

        // 1. Install: nothing installed yet, the real latest release.
        var empty = Path.Combine(Path.GetTempPath(), "wz-shot-new-" + Guid.NewGuid().ToString("N"));
        await Shoot(new SyncSession((_, _) => Task.FromResult(live), downloader), new WindowFixture(empty), output, "built-install", null);

        // 2 + 3. Check and Review: an empty install against the real release (every managed file is new).
        var installed = Path.Combine(Path.GetTempPath(), "wz-shot-installed-" + Guid.NewGuid().ToString("N"));
        GameInstall.Prepare(installed);
        try
        {
            await Shoot(new SyncSession((_, _) => Task.FromResult(live), downloader), new WindowFixture(installed), output, "built-check",
                async window =>
                {
                    Assert.Equal(Visibility.Visible, Control<StackPanel>(window, "CheckPane").Visibility);
                    await Task.CompletedTask;
                });
            await Shoot(new SyncSession((_, _) => Task.FromResult(live), downloader), new WindowFixture(installed), output, "built-review",
                async window =>
                {
                    Control<Button>(window, "PackCardButton").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                    await WaitUntilAsync(() => Control<Grid>(window, "ReviewPane").Visibility == Visibility.Visible);
                });

            // 4. Play: the install matches its release.
            var upToDate = ManifestParser.Parse($$"""
                {"schema":1,"pack":"full","version":"{{live.Version}}","minecraft":"1.21.1","loader":"neoforge-21.1.265","managed":["mods/"],"files":[]}
                """);
            await Shoot(new SyncSession((_, _) => Task.FromResult(upToDate), downloader), new WindowFixture(installed), output, "built-play", null);

            // 5. Play with the optional mods card: stand-ins named like the owner's LITE jars, Create: Sky clouds turned off.
            var lite = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "curseforge", "minecraft", "Instances", "Wars & Zombies ULTIMATE (FPS)");
            var rows = new List<string>();
            foreach (var prefix in new[] { "DistantHorizons-", "rustling_leaves-", "createsky-" })
            {
                var name = Directory.Exists(Path.Combine(lite, "mods"))
                    ? Directory.EnumerateFiles(Path.Combine(lite, "mods"), prefix + "*.jar").Select(Path.GetFileName).FirstOrDefault() ?? prefix + "1.jar" : prefix + "1.jar";
                var bytes = System.Text.Encoding.UTF8.GetBytes(prefix);
                File.WriteAllBytes(Path.Combine(installed, "mods", name), bytes);
                var sha = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes));
                rows.Add($$"""{"path":"mods/{{name}}","sha256":"{{sha}}","size":{{bytes.Length}},"source":"github","url":"https://github.com/Flinterino/wz-sync/releases/download/{{live.Version}}/{{sha}}.jar","page":null,"availability":"download","reason":null}""");
            }
            Directory.CreateDirectory(Path.Combine(installed, "config"));
            File.WriteAllText(Path.Combine(installed, "config", "createsky-client.toml"), "[clouds]\n\tenabled = false\n");
            var withExtras = ManifestParser.Parse($$"""
                {"schema":1,"pack":"lite","version":"{{live.Version}}","minecraft":"1.21.1","loader":"neoforge-21.1.265","managed":["mods/"],"files":[{{string.Join(",", rows)}}]}
                """);
            await Shoot(new SyncSession((_, _) => Task.FromResult(withExtras), downloader), new WindowFixture(installed), output, "built-play-optional", null);
        }
        finally { Directory.Delete(installed, true); }
    });

    private static async Task Shoot(SyncSession session, WindowFixture fixture, string output, string name, Func<Window, Task>? act)
    {
        var window = new MainWindow(session, fixture);
        try
        {
            await window.CheckEverythingAsync(automatic: false);
            if (act != null) await act(window);
            var root = (FrameworkElement)window.Content;
            for (var pass = 0; pass < 3; pass++)
            {
                root.Measure(new Size(Width, Height));
                root.Arrange(new Rect(0, 0, Width, Height));
                root.UpdateLayout();
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            }
            var bitmap = new RenderTargetBitmap(Width * 2, Height * 2, 192, 192, PixelFormats.Pbgra32);
            var ground = new DrawingVisual();
            using (var context = ground.RenderOpen())
                context.DrawRectangle((Brush)window.FindResource("Paper"), null, new Rect(0, 0, Width, Height));
            bitmap.Render(ground);
            bitmap.Render(root);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var file = File.Create(Path.Combine(output, name + ".png"));
            encoder.Save(file);
        }
        finally { window.Close(); }
    }
}
