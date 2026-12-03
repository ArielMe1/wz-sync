using System.Formats.Tar;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using WzStandalone;

namespace WzSync.App.Tests;

/// <summary>The Java 21 packed inside release launchers for NeoForge's installer (owner, 03.12.2026).</summary>
public sealed class BundledJavaTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("wz-java-unpack-").FullName;
    private static readonly string Java = OperatingSystem.IsWindows() ? "java.exe" : "java";

    [Fact]
    public void Every_launcher_build_has_one_exact_Temurin_21_archive()
    {
        Assert.Equal(["win-x64", "linux-x64", "osx-arm64", "osx-x64"], BundledJava.Pins.Select(pin => pin.Runtime));
        Assert.All(BundledJava.Pins, pin =>
        {
            Assert.Matches("^[0-9a-f]{64}$", pin.Sha256);
            Assert.InRange(pin.Size, 30_000_000, 80_000_000);
            Assert.StartsWith("https://github.com/adoptium/temurin21-binaries/releases/download/jdk-21.", pin.Url);
            Assert.Equal(pin.Runtime == "win-x64", pin.IsZip);
        });
    }

    [Fact]
    public void A_zip_is_unpacked_once_and_reused()
    {
        var archive = Zip("jdk-21.0.13.1+2-jre/bin/" + Java, "jdk-21.0.13.1+2-jre/release");
        var pin = PinFor(archive, "win-x64.zip");
        var java = BundledJava.Unpack(new MemoryStream(archive), root, [pin]);
        Assert.EndsWith(Path.Combine("jdk-21.0.13.1+2-jre", "bin", Java), java);
        File.WriteAllText(java, "still the same unpack");
        Assert.Equal(java, BundledJava.Unpack(new MemoryStream(archive), root, [pin]));
        Assert.Equal("still the same unpack", File.ReadAllText(java));
    }

    [Fact]
    public void A_macOS_tar_gz_finds_java_inside_Contents_Home()
    {
        var archive = TarGz("jdk-21.0.13.1+2-jre/Contents/Home/bin/" + Java, "jdk-21.0.13.1+2-jre/Contents/Info.plist");
        var java = BundledJava.Unpack(new MemoryStream(archive), root, [PinFor(archive, "mac.tar.gz")]);
        Assert.EndsWith(Path.Combine("Contents", "Home", "bin", Java), java);
    }

    [Fact]
    public void An_archive_that_is_not_pinned_or_has_no_java_is_refused_and_leaves_nothing()
    {
        var archive = Zip("jdk/bin/" + Java);
        Assert.Throws<InvalidDataException>(() => BundledJava.Unpack(new MemoryStream(archive), root, [PinFor(Zip("other/bin/" + Java), "x.zip")]));
        var noJava = Zip("jdk/lib/modules");
        Assert.Throws<InvalidDataException>(() => BundledJava.Unpack(new MemoryStream(noJava), root, [PinFor(noJava, "x.zip")]));
        Assert.Empty(Directory.GetFileSystemEntries(root));
    }

    [Fact]
    public void The_real_packed_Java_unpacks_and_runs_when_its_archive_is_at_hand()
    {
        // Build-Launcher keeps the pinned archives in this cache (CI builds before testing); elsewhere there's nothing to check.
        var cache = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WzSync", "build-cache", "java");
        var runtime = OperatingSystem.IsWindows() ? "win-x64" : !OperatingSystem.IsMacOS() ? "linux-x64"
            : System.Runtime.InteropServices.RuntimeInformation.OSArchitecture == System.Runtime.InteropServices.Architecture.Arm64 ? "osx-arm64" : "osx-x64";
        var pin = BundledJava.Pins.Single(pin => pin.Runtime == runtime);
        var archive = Path.Combine(cache, pin.Sha256 + (pin.IsZip ? ".zip" : ".tar.gz"));
        if (!File.Exists(archive)) return;
        string java;
        using (var stream = File.OpenRead(archive)) java = BundledJava.Unpack(stream, root, BundledJava.Pins);
        using var run = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(java, "-version")
        {
            RedirectStandardError = true, RedirectStandardOutput = true, CreateNoWindow = true
        })!;
        var text = run.StandardError.ReadToEnd() + run.StandardOutput.ReadToEnd();
        run.WaitForExit();
        Assert.Equal(0, run.ExitCode);
        Assert.Contains("21.0.13", text);
    }

    private static BundledJava.Pin PinFor(byte[] archive, string name) =>
        new("test", Convert.ToHexStringLower(SHA256.HashData(archive)), archive.Length, "https://example.invalid/" + name);

    private static byte[] Zip(params string[] files)
    {
        var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
            foreach (var file in files)
                using (var entry = zip.CreateEntry(file).Open()) entry.Write("x"u8);
        return buffer.ToArray();
    }

    private static byte[] TarGz(params string[] files)
    {
        var buffer = new MemoryStream();
        using (var gzip = new GZipStream(buffer, CompressionLevel.Fastest, leaveOpen: true))
        using (var tar = new TarWriter(gzip))
            foreach (var file in files)
                tar.WriteEntry(new PaxTarEntry(TarEntryType.RegularFile, file) { DataStream = new MemoryStream("x"u8.ToArray()) });
        return buffer.ToArray();
    }

    public void Dispose() => Directory.Delete(root, true);
}
