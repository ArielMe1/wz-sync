using System.Formats.Tar;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;

namespace WzStandalone;

/// <summary>
/// The Java 21 packed inside release builds of the launcher, for NeoForge's installer, so players never install or pick
/// Java (owner, 03.12.2026). It is one of the exact Eclipse Temurin archives pinned in java-runtime.tsv, unpacked once
/// into the launcher's own folder. Development builds carry none and fall back to finding or asking for Java.
/// </summary>
internal static class BundledJava
{
    private const string ArchiveResource = "WzStandalone.java-runtime";
    private const string Ready = ".wz-java-ready";

    internal sealed record Pin(string Runtime, string Sha256, long Size, string Url)
    {
        internal bool IsZip => Url.EndsWith(".zip", StringComparison.Ordinal);
    }

    internal static IReadOnlyList<Pin> Pins { get; } = ReadPins();

    /// <summary>bin/java of the packed Java, unpacked first if needed; null in a build without one.</summary>
    internal static string? Ensure()
    {
        using var archive = typeof(BundledJava).Assembly.GetManifestResourceStream(ArchiveResource);
        return archive == null ? null : Unpack(archive, Path.Combine(GamePlatform.LocalAppData, "WarsAndZombiesSync", "java"), Pins);
    }

    /// <summary>Unpacks a pinned archive into root/&lt;its SHA-256&gt; (once) and returns its bin/java.</summary>
    internal static string Unpack(Stream archive, string root, IReadOnlyList<Pin> pins)
    {
        var sha = Convert.ToHexStringLower(SHA256.HashData(archive));
        var pin = pins.FirstOrDefault(pin => pin.Sha256 == sha && pin.Size == archive.Length)
            ?? throw new InvalidDataException("The packed Java isn't one of the pinned Java 21 builds.");
        var folder = Path.Combine(root, sha[..16]);
        if (File.Exists(Path.Combine(folder, Ready)) && JavaIn(folder) is { } ready) return ready;
        Directory.CreateDirectory(root);
        if (Directory.Exists(folder)) Directory.Delete(folder, true);   // an unpack that didn't finish
        var staging = Directory.CreateDirectory(folder + ".unpacking-" + Guid.NewGuid().ToString("N")).FullName;
        try
        {
            archive.Position = 0;
            if (pin.IsZip) ZipFile.ExtractToDirectory(archive, staging);
            else
            {
                using var gzip = new GZipStream(archive, CompressionMode.Decompress, leaveOpen: true);
                TarFile.ExtractToDirectory(gzip, staging, overwriteFiles: false);
            }
            _ = JavaIn(staging) ?? throw new InvalidDataException("The packed Java has no bin/java.");
            File.WriteAllText(Path.Combine(staging, Ready), sha);
            Directory.Move(staging, folder);
        }
        finally
        {
            if (Directory.Exists(staging)) Directory.Delete(staging, true);
        }
        return JavaIn(folder)!;
    }

    // The archive's one top folder holds bin/java (bin\java.exe on Windows), or Contents/Home/bin/java on macOS.
    private static string? JavaIn(string folder)
    {
        var tops = Directory.GetDirectories(folder);
        if (tops.Length != 1) return null;
        var name = OperatingSystem.IsWindows() ? "java.exe" : "java";
        return new[] { Path.Combine(tops[0], "bin", name), Path.Combine(tops[0], "Contents", "Home", "bin", name) }
            .FirstOrDefault(File.Exists);
    }

    private static Pin[] ReadPins()
    {
        using var stream = typeof(BundledJava).Assembly.GetManifestResourceStream("WzStandalone.java-runtime.tsv")
            ?? throw new InvalidDataException("The Java pin list is missing.");
        using var reader = new StreamReader(stream);
        var pins = new List<Pin>();
        while (reader.ReadLine() is { } line)
        {
            if (line.Length == 0 || line.StartsWith('#')) continue;
            var cells = line.Split('\t');
            if (cells.Length != 4 || !long.TryParse(cells[2], out var size)) throw new InvalidDataException("A Java pin line is malformed.");
            pins.Add(new Pin(cells[0], cells[1], size, cells[3]));
        }
        return pins.ToArray();
    }
}
