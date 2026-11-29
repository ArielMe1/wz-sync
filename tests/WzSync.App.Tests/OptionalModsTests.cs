using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using WzSync.Core;
using static WzSync.App.Tests.MainWindowTests;

namespace WzSync.App.Tests;

// Optional mods (owner, 29.11.2026). Real names and the real Create: Sky config come from the owner's LATEST Lite pack
// when it's on this PC; everything is copied to a temp install first, so the real instance is never touched.
[Collection("WPF windows")]
public sealed class OptionalModsTests : IDisposable
{
    private static readonly string Lite = Environment.GetEnvironmentVariable("WZ_LITE_INSTANCE") ??
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "curseforge", "minecraft", "Instances", "Wars & Zombies ULTIMATE (FPS)");
    private readonly string root = Path.Combine(Path.GetTempPath(), "wz-optional-" + Guid.NewGuid().ToString("N"));
    private readonly IReadOnlyList<OptionalMod> mods = OptionalMods.Load();

    public OptionalModsTests()
    {
        GameInstall.Prepare(root);
        Directory.CreateDirectory(Path.Combine(root, "config"));
        foreach (var prefix in new[] { "DistantHorizons-", "rustling_leaves-", "createsky-" })
        {
            var real = Directory.Exists(Path.Combine(Lite, "mods"))
                ? Directory.EnumerateFiles(Path.Combine(Lite, "mods"), prefix + "*.jar").Select(Path.GetFileName).FirstOrDefault() : null;
            File.WriteAllText(Path.Combine(root, "mods", real ?? prefix + "test.jar"), prefix + " stand-in bytes");
        }
        var config = Path.Combine(Lite, "config", "createsky-client.toml");
        File.WriteAllText(Path.Combine(root, "config", "createsky-client.toml"), File.Exists(config) ? File.ReadAllText(config)
            : "[clouds]\n\t#Clouds on or off\n\tenabled = true\n\tcloudHeight = 192\n\n[shadows]\n\tcloudShadows = true\n");
    }

    public void Dispose() => Directory.Delete(root, true);

    private OptionalMod Mod(string id) => mods.Single(mod => mod.Id == id);
    private ProfilePaths Install => GameInstall.Open(root);

    [Fact]
    public void The_list_is_data_with_the_owners_three_entries()
    {
        Assert.Equal(new[] { "distanthorizons", "createsky-clouds", "rustling_leaves" }, mods.Select(mod => mod.Id));
        Assert.Equal("config/createsky-client.toml", Mod("createsky-clouds").File);
        Assert.All(mods, mod => Assert.False(string.IsNullOrWhiteSpace(mod.Disclaimer)));
    }

    [Theory]
    [InlineData("""{"id":"x1","label":"X","kind":"delete-everything","jarPrefix":"abc-","disclaimer":""}""")]
    [InlineData("""{"id":"x1","label":"X","kind":"config","jarPrefix":"abc-","disclaimer":"","file":"config/../../evil.toml","key":"k","on":"true","off":"false"}""")]
    [InlineData("""{"id":"x1","label":"X","kind":"config","jarPrefix":"abc-","disclaimer":"","file":"mods/a.toml","key":"k","on":"true","off":"false"}""")]
    [InlineData("""{"id":"x1","label":"X","kind":"remove-jar","jarPrefix":"a","disclaimer":""}""")]
    [InlineData("""{"id":"x1","label":"X","kind":"remove-jar","jarPrefix":"../mods-","disclaimer":""}""")]
    public void Unsafe_or_unknown_entries_are_refused(string entry)
    {
        using var json = new MemoryStream(Encoding.UTF8.GetBytes("{\"schema\":1,\"mods\":[" + entry + "]}"));
        Assert.Throws<InvalidDataException>(() => OptionalMods.Parse(json));
    }

    [Fact]
    public void Create_sky_toggle_changes_only_clouds_enabled_and_restores_exactly()
    {
        var path = Path.Combine(root, "config", "createsky-client.toml");
        var original = File.ReadAllText(path);
        var sky = Mod("createsky-clouds");
        Assert.Equal(OptionalState.On, OptionalMods.State(Install, sky));

        OptionalMods.SetEnabled(Install, sky, on: false, checkGameClosed: false);
        var off = File.ReadAllText(path);
        Assert.Equal("false", OptionalMods.ReadTomlValue(off, "clouds", "enabled"));
        Assert.Equal("true", OptionalMods.ReadTomlValue(off, "shadows", "cloudShadows"));   // other sections untouched
        Assert.Equal(original.Split('\n').Length, off.Split('\n').Length);
        Assert.Equal(OptionalState.Off, OptionalMods.State(Install, sky));

        OptionalMods.SetEnabled(Install, sky, on: true, checkGameClosed: false);
        Assert.Equal(original, File.ReadAllText(path));
    }

    [Fact]
    public void Create_sky_toggle_writes_the_key_when_the_config_doesnt_exist_yet()
    {
        File.Delete(Path.Combine(root, "config", "createsky-client.toml"));
        OptionalMods.SetEnabled(Install, Mod("createsky-clouds"), on: false, checkGameClosed: false);
        Assert.Equal("false", OptionalMods.ReadTomlValue(File.ReadAllText(Path.Combine(root, "config", "createsky-client.toml")), "clouds", "enabled"));
    }

    [Fact]
    public void Turning_a_jar_mod_off_parks_it_and_leaves_it_out_of_the_manifest()
    {
        var dh = Mod("distanthorizons");
        var jar = Directory.EnumerateFiles(Path.Combine(root, "mods"), "DistantHorizons-*.jar").Single();
        OptionalMods.SetEnabled(Install, dh, on: false, checkGameClosed: false);
        Assert.False(File.Exists(jar));
        Assert.True(File.Exists(Path.Combine(root, OptionalMods.DisabledFolder, Path.GetFileName(jar))));
        Assert.Equal(OptionalState.Off, OptionalMods.State(Install, dh));
        Assert.Equal(OptionalState.On, OptionalMods.State(Install, Mod("rustling_leaves")));

        var manifest = Manifest(("mods/" + Path.GetFileName(jar), "dh"), ("mods/other.jar", "other"));
        var narrowed = OptionalMods.Filter(manifest, [dh]);
        Assert.Equal(new[] { "mods/other.jar" }, narrowed.Files.Select(file => file.Path));
        Assert.Equal(manifest.Version, narrowed.Version);

        OptionalMods.SetEnabled(Install, dh, on: true, checkGameClosed: false);
        Assert.True(File.Exists(jar));
        Assert.Equal(OptionalState.On, OptionalMods.State(Install, dh));
    }

    [Fact]
    public Task Play_step_shows_the_toggles_and_a_check_does_not_bring_a_turned_off_mod_back() => OnDispatcherAsync(async () =>
    {
        var jar = Directory.EnumerateFiles(Path.Combine(root, "mods"), "DistantHorizons-*.jar").Single();
        var others = Directory.EnumerateFiles(Path.Combine(root, "mods")).Where(file => file != jar).ToArray();
        // The release lists every jar in the install, so the install is up to date before the toggle.
        var manifest = Manifest(Directory.EnumerateFiles(Path.Combine(root, "mods"))
            .Select(file => ("mods/" + Path.GetFileName(file), File.ReadAllText(file))).ToArray());
        using var downloader = new VerifiedDownloader();
        var session = new SyncSession((_, _) => Task.FromResult(manifest), downloader);
        var window = new MainWindow(session, new WindowFixture(root));
        try
        {
            await window.CheckEverythingAsync(automatic: false);
            Assert.Equal(Visibility.Visible, Control<Grid>(window, "PlayPane").Visibility);
            var rows = Control<ItemsControl>(window, "OptionalList").Items.Cast<OptionalRow>().ToArray();
            Assert.Equal(3, rows.Length);
            Assert.All(rows, row => Assert.True(row.IsOn));

            var toggle = new CheckBox { Tag = rows.Single(row => row.Mod.Id == "distanthorizons"), IsChecked = false };
            toggle.Click += (sender, args) => { };
            typeof(MainWindow).GetMethod("OptionalToggle_Click", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
                .Invoke(window, [toggle, new RoutedEventArgs(ButtonBase.ClickEvent)]);
            Assert.False(File.Exists(jar));

            await window.CheckEverythingAsync(automatic: false);
            Assert.Equal("up to date", Control<TextBlock>(window, "PackState").Text);        // not re-added
            Assert.Equal(Visibility.Visible, Control<Grid>(window, "PlayPane").Visibility);
            Assert.All(others, file => Assert.True(File.Exists(file)));
        }
        finally { window.Close(); }
    });

    private static SyncManifest Manifest(params (string Path, string Content)[] files)
    {
        var rows = string.Join(",", files.Select(file =>
        {
            var bytes = Encoding.UTF8.GetBytes(file.Content);
            var sha = Convert.ToHexStringLower(SHA256.HashData(bytes));
            return $$"""{"path":"{{file.Path}}","sha256":"{{sha}}","size":{{bytes.Length}},"source":"github","url":"https://github.com/Flinterino/wz-sync/releases/download/test-v1/{{sha}}.jar","page":null,"availability":"download","reason":null}""";
        }));
        return ManifestParser.Parse($$"""{"schema":1,"pack":"lite","version":"test-v1","minecraft":"1.21.1","loader":"neoforge-21.1.265","managed":["mods/"],"files":[{{rows}}]}""");
    }
}
