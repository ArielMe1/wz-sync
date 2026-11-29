using System.IO;
using System.Text.Json;
using WzStandalone;
using WzSync.Core;

namespace WzSync.App;

/// <summary>Launcher settings kept on this PC: where the pack is installed and how much memory Minecraft gets.</summary>
internal sealed record LauncherSettings(string? InstallPath = null, int? MemoryGiB = null, string[]? OptionalOff = null);

/// <summary>The standalone Wars &amp; Zombies install: one pack, its own folder, played through the official launcher.</summary>
internal static class GameInstall
{
    // One modpack for everyone: Lite (owner, 28.11.2026; Full is no longer a release target). Releases still carry
    // both manifest pairs because the release validator requires them; the launcher reads Lite.
    internal const PackChoice Pack = PackChoice.Lite;
    private const string MarkerName = "instance.json";

    internal static string LocalAppData => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    internal static string DefaultPath => Path.Combine(LocalAppData, "WarsAndZombies");
    // Earlier launchers created "Standalone Lite" here; an existing one is adopted instead of installing again.
    internal static string LegacyPath => LiteInstance.GetPath(LocalAppData);
    private static string SettingsPath => Path.Combine(LocalAppData, "WarsAndZombiesSync", "settings.json");

    internal static string ResolvePath(LauncherSettings settings) =>
        settings.InstallPath ?? (IsInstalled(LegacyPath) ? LegacyPath : DefaultPath);

    internal static bool IsInstalled(string root)
    {
        try { Open(root); return true; }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or ArgumentException)
        {
            return false;
        }
    }

    /// <summary>Opens an install created by this launcher (or a legacy Standalone Lite install).</summary>
    internal static ProfilePaths Open(string root)
    {
        var paths = new ProfilePaths(root);
        var marker = Path.Combine(paths.Root, MarkerName);
        if (!File.Exists(marker) || (File.GetAttributes(marker) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("This folder has no Wars & Zombies install.");
        using var stream = File.OpenRead(marker);
        if (stream.Length > 4096) throw new InvalidDataException("The install marker is too large.");
        using var json = JsonDocument.Parse(stream);
        var meta = json.RootElement;
        var loader = meta.TryGetProperty("loader", out var l) ? l.GetString() : null;
        var pack = meta.TryGetProperty("pack", out var p) ? p.GetString() : null;
        var imported = meta.TryGetProperty("imported", out var i) && i.ValueKind == JsonValueKind.True;
        if (loader != LiteInstance.LoaderVersion || !(pack == "wz" || pack == "lite" && imported))
            throw new InvalidDataException("This folder has no Wars & Zombies install.");
        return paths;
    }

    /// <summary>Creates the install folder and its marker. A new folder must be empty, so nothing of the player's is mixed in.</summary>
    internal static ProfilePaths Prepare(string root)
    {
        if (!Path.IsPathFullyQualified(root)) throw new InvalidDataException("Choose a full folder path.");
        if (IsInstalled(root)) return Open(root);
        Directory.CreateDirectory(root);
        var paths = new ProfilePaths(root);
        if (Directory.EnumerateFileSystemEntries(paths.Root).Any())
            throw new InvalidDataException("Choose an empty folder for the install.");
        Directory.CreateDirectory(Path.Combine(paths.Root, "mods"));
        paths.CheckRoot();
        using (var file = new FileStream(Path.Combine(paths.Root, MarkerName), FileMode.CreateNew, FileAccess.Write, FileShare.None))
            JsonSerializer.Serialize(file, new { schema = 2, pack = "wz", minecraft = LiteInstance.MinecraftVersion, loader = LiteInstance.LoaderVersion, javaMajor = 21 });
        return Open(root);
    }

    /// <summary>A full-pack release lists all of mods/ as managed; the narrow update feed cannot install from scratch.</summary>
    internal static bool CanInstallFrom(SyncManifest manifest) => manifest.Managed.Contains("mods/");

    internal static string OfficialRoot => StandaloneSetup.OfficialRoot;
    internal static bool HasOfficialLauncher =>
        File.Exists(Path.Combine(OfficialRoot, "launcher_profiles.json")) ||
        File.Exists(Path.Combine(OfficialRoot, "launcher_profiles_microsoft_store.json"));

    /// <summary>Java 21 that the official Minecraft Launcher downloads for 1.21.1 (Store and classic launcher).</summary>
    internal static string? FindLauncherJava()
    {
        var tail = Path.Combine("runtime", "java-runtime-delta", "windows-x64", "java-runtime-delta", "bin", "javaw.exe");
        string[] candidates =
        [
            Path.Combine(LocalAppData, "Packages", "Microsoft.4297127D64EC6_8wekyb3d8bbwe", "LocalCache", "Local", tail),
            Path.Combine(OfficialRoot, tail)
        ];
        return candidates.FirstOrDefault(File.Exists);
    }

    internal static LauncherSettings ReadSettings()
    {
        try
        {
            var file = new FileInfo(SettingsPath);
            if (!file.Exists || file.Length > 4096 || (file.Attributes & FileAttributes.ReparsePoint) != 0) return new();
            var settings = JsonSerializer.Deserialize<LauncherSettings>(File.ReadAllBytes(file.FullName)) ?? new();
            return settings.InstallPath is { } path && !Path.IsPathFullyQualified(path) ? settings with { InstallPath = null } : settings;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { return new(); }
    }

    internal static void SaveSettings(LauncherSettings settings)
    {
        var directory = Path.GetDirectoryName(SettingsPath)!;
        try
        {
            Directory.CreateDirectory(directory);
            new ProfilePaths(directory).CheckRoot();
            var temporary = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                File.WriteAllBytes(temporary, JsonSerializer.SerializeToUtf8Bytes(settings));
                File.Move(temporary, SettingsPath, overwrite: true);
            }
            finally { File.Delete(temporary); }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException) { }
    }
}

/// <summary>The memory slider's range follows this PC; the recommendation is today's rule (two thirds of RAM, at most 10 GB).</summary>
internal static class MemoryPlan
{
    internal const int Minimum = 4;
    internal const int KeepFree = 8;
    private const long GiB = 1024L * 1024 * 1024;

    internal static int TotalGiB(long bytes) => bytes <= 0 ? 8 : (int)(bytes / GiB);
    internal static int Maximum(int totalGiB) => Math.Max(Minimum, totalGiB - KeepFree);
    internal static int Recommended(int totalGiB) =>
        Math.Clamp(OfficialLauncherProfile.RecommendHeap(totalGiB * GiB), Minimum, Maximum(totalGiB));
    internal static int Clamp(int value, int totalGiB) => Math.Clamp(value, Minimum, Maximum(totalGiB));
    internal static int ThisPcGiB => TotalGiB(GC.GetGCMemoryInfo().TotalAvailableMemoryBytes);
}
