using System.IO;
using System.Text.Json;
using WzStandalone;
using WzSync.Core;

namespace WzSync.App;

internal static class StandaloneSetup
{
    internal static string AppData => GamePlatform.LocalAppData;
    internal static string Instance => LiteInstance.GetPath(AppData);
    internal static string OfficialRoot => GamePlatform.MinecraftRoot;
    internal static bool HasLoader => File.Exists(Path.Combine(OfficialRoot, "versions", LiteInstance.LoaderVersion,
        LiteInstance.LoaderVersion + ".json"));

    internal static ProfileCandidate? Profile
    {
        get
        {
            if (!Directory.Exists(Instance)) return null;
            try
            {
                return new ProfileCandidate("Wars & Zombies Lite (Standalone)", Open(Instance).Root, IsStandalone: true);
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or JsonException)
            {
                return null;
            }
        }
    }

    internal static ProfilePaths Open(string directory)
    {
        var paths = new ProfilePaths(directory);
        if (!string.Equals(paths.Root, Instance, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Select the Lite installation created by this launcher.");
        var marker = Path.Combine(paths.Root, "instance.json");
        if ((File.GetAttributes(marker) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("Linked standalone profile markers are forbidden.");
        using var stream = File.OpenRead(marker);
        using var json = JsonDocument.Parse(stream);
        var root = json.RootElement;
        if (!root.TryGetProperty("imported", out var imported) || imported.ValueKind != JsonValueKind.True ||
            !root.TryGetProperty("loader", out var loader) || loader.GetString() != LiteInstance.LoaderVersion)
            throw new InvalidDataException("Import the verified Lite files first.");
        return paths;
    }

    internal static void RequireLauncherClosed()
    {
        if (GamePlatform.LauncherRunning())
            throw new InvalidDataException("Close the official Minecraft Launcher before setup, then try again.");
    }

    internal static void OpenOfficialLauncher() => GamePlatform.OpenOfficialLauncher();
}
