using System.IO;
using WzStandalone;
using WzSync.Core;

namespace WzSync.App.Tests;

public sealed class GameInstallTests
{
    [Fact]
    public void A_Java_21_installed_the_usual_way_is_found_on_macOS_and_Linux()
    {
        var home = Directory.CreateTempSubdirectory("wz-java-").FullName;
        try
        {
            string Jdk(string folder, string version)
            {
                Directory.CreateDirectory(Path.Combine(folder, "bin"));
                File.WriteAllText(Path.Combine(folder, "bin", "java"), "");
                File.WriteAllText(Path.Combine(folder, "release"), $"IMPLEMENTOR=\"Eclipse Adoptium\"\nJAVA_VERSION=\"{version}\"\n");
                return Path.Combine(folder, "bin", "java");
            }
            // Temurin's Mac layout: <name>.jdk/Contents/Home. Only the Java 21 one counts.
            var macJdks = Path.Combine(home, "Library", "Java", "JavaVirtualMachines");
            var mac17 = Jdk(Path.Combine(macJdks, "temurin-17.jdk", "Contents", "Home"), "17.0.12");
            var mac21 = Jdk(Path.Combine(macJdks, "temurin-21.jdk", "Contents", "Home"), "21.0.5");
            var onMac = GamePlatform.SystemJavaHomes(GamePlatform.Kind.MacOS, home, null).Select(GamePlatform.Java21In).ToArray();
            Assert.Contains(mac21, onMac);
            Assert.DoesNotContain(mac17, onMac);
            var linux21 = Jdk(Path.Combine(home, ".jdks", "jdk-21"), "21");
            Assert.Contains(linux21, GamePlatform.SystemJavaHomes(GamePlatform.Kind.Linux, home, null).Select(GamePlatform.Java21In));
            Assert.Equal(mac21, GamePlatform.Java21In(GamePlatform.SystemJavaHomes(GamePlatform.Kind.Linux, home,
                Path.Combine(macJdks, "temurin-21.jdk", "Contents", "Home")).First()));   // JAVA_HOME first
            Assert.Empty(GamePlatform.SystemJavaHomes(GamePlatform.Kind.Windows, home, Path.Combine(home, ".jdks", "jdk-21")));
        }
        finally { Directory.Delete(home, true); }
    }

    [Theory]
    [InlineData(31, 23, 10)]   // this PC: slider stops at RAM - 8, recommended 2/3 capped at 10
    [InlineData(16, 8, 8)]     // the recommendation never passes the slider's end
    [InlineData(8, 4, 4)]      // small PCs still get the 4 GB minimum
    [InlineData(64, 56, 10)]
    public void Memory_range_follows_the_pc(int ram, int maximum, int recommended)
    {
        Assert.Equal(maximum, MemoryPlan.Maximum(ram));
        Assert.Equal(recommended, MemoryPlan.Recommended(ram));
        Assert.Equal(MemoryPlan.Minimum, MemoryPlan.Clamp(1, ram));
        Assert.Equal(maximum, MemoryPlan.Clamp(999, ram));
    }

    [Fact]
    public void Heap_flag_accepts_memory_above_the_recommendation()
    {
        Assert.EndsWith("-Xmx23G", OfficialLauncherProfile.WithHeapLimit("-Xmx2G", 23));
        Assert.Throws<ArgumentOutOfRangeException>(() => OfficialLauncherProfile.WithHeapLimit("", 1));
    }

    [Fact]
    public void Prepare_creates_a_marked_install_and_refuses_a_folder_with_other_files()
    {
        var root = Path.Combine(Path.GetTempPath(), "wz-install-" + Guid.NewGuid().ToString("N"));
        var busy = Directory.CreateTempSubdirectory("wz-busy-").FullName;
        try
        {
            Assert.False(GameInstall.IsInstalled(root));
            GameInstall.Prepare(root);
            Assert.True(GameInstall.IsInstalled(root));
            Assert.True(Directory.Exists(Path.Combine(root, "mods")));
            Assert.Equal(new ProfilePaths(root).Root, GameInstall.Prepare(root).Root);   // idempotent

            File.WriteAllText(Path.Combine(busy, "my world.txt"), "keep");
            Assert.Throws<InvalidDataException>(() => GameInstall.Prepare(busy));
            Assert.False(GameInstall.IsInstalled(busy));
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
            Directory.Delete(busy, true);
        }
    }

    [Fact]
    public void Legacy_standalone_lite_installs_are_adopted()
    {
        var root = Directory.CreateTempSubdirectory("wz-legacy-").FullName;
        try
        {
            File.WriteAllText(Path.Combine(root, "instance.json"),
                """{"schema":1,"pack":"lite","minecraft":"1.21.1","loader":"neoforge-21.1.265","javaMajor":21,"imported":true}""");
            Assert.True(GameInstall.IsInstalled(root));
            File.WriteAllText(Path.Combine(root, "instance.json"),
                """{"schema":1,"pack":"lite","minecraft":"1.21.1","loader":"neoforge-21.1.265","javaMajor":21,"imported":false}""");
            Assert.False(GameInstall.IsInstalled(root));
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void Only_a_full_pack_release_can_install_from_scratch()
    {
        const string head = """{"schema":1,"pack":"full","version":"v1","minecraft":"1.21.1","loader":"neoforge-21.1.265",""";
        Assert.True(GameInstall.CanInstallFrom(ManifestParser.Parse(head + """ "managed":["mods/"],"files":[]}""")));
        Assert.False(GameInstall.CanInstallFrom(ManifestParser.Parse(head + """ "managed":["mods/a.jar"],"files":[]}""")));
    }
}
