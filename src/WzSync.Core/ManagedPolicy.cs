

namespace WzSync.Core;

public static class ManagedPolicy
{
    /// <summary>
    /// Tools pack mods run (ffmpeg, ffprobe, yt-dlp), as exact path and SHA-256 pairs fixed in the launcher
    /// (pinned-files.tsv). A manifest can ship them, never change them.
    /// </summary>
    public static IReadOnlyDictionary<string, string> PinnedFiles { get; } = LoadPinnedFiles();

    /// <summary>Empty folders pack mods expect; the launcher creates them in an install.</summary>
    public static IReadOnlyList<string> PackFolders { get; } = Array.AsReadOnly(new[] { "vista_web_content_cache" });

    public static IReadOnlyList<string> Rules { get; } = Array.AsReadOnly(new[]
    {
        "config/DistantHorizons.toml", "config/defaultoptions/options.txt", "config/defaultoptions/keybindings.txt", "config/analoglib/analoglib.client.toml",
        "config/better_cloud_shadows.json", "config/cirrus-client.json",
        "config/eclipticseasons-client.toml", "config/entity_texture_features.json",
        "config/livingwind-client.toml", "config/particlerain/config.json",
        "config/particlerain/particles.json", "config/pb_world_impact-client.toml",
        "config/sable_ragdoll_revival-client.toml", "config/seasonalfoliage-client.toml",
        "config/sodium-options.json", "config/spice_of_life_berry/client.toml",
        "config/streamsreflowing-client.properties",
        "config/subtle_effects/entities.toml", "config/subtle_effects/environment.toml",
        "config/subtle_effects/general.toml", "config/vista-client.toml"
    }.Concat(PinnedFiles.Keys).Append("mods/").ToArray());

    private static Dictionary<string, string> LoadPinnedFiles()
    {
        using var stream = typeof(ManagedPolicy).Assembly.GetManifestResourceStream("WzSync.Core.pinned-files.tsv")
            ?? throw new InvalidDataException("The pinned file list is missing.");
        using var reader = new StreamReader(stream);
        var pinned = new Dictionary<string, string>(StringComparer.Ordinal);
        while (reader.ReadLine() is { } line)
        {
            if (line.Length == 0 || line.StartsWith('#')) continue;
            if (line.Split('\t') is not [var path, var hash] || !System.Text.RegularExpressions.Regex.IsMatch(hash, "^[0-9a-f]{64}\\z") ||
                path.StartsWith("mods/", StringComparison.Ordinal) || path.StartsWith("config/", StringComparison.Ordinal))
                throw new InvalidDataException("pinned-files.tsv holds a line that isn't an exact path and SHA-256 pair.");
            ValidateRelative(path);
            pinned.Add(path, hash);
        }
        return pinned;
    }

    /// <summary>Throws unless a pinned path carries exactly the SHA-256 fixed in the launcher.</summary>
    internal static void CheckPinned(string path, string sha256)
    {
        if (PinnedFiles.TryGetValue(path, out var pinned) && !string.Equals(pinned, sha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("A shipped tool doesn't match the build fixed in the launcher.");
    }

    /// <summary>Creates the empty folders pack mods expect, inside the profile only.</summary>
    public static void EnsurePackFolders(ProfilePaths profile)
    {
        foreach (var folder in PackFolders) Directory.CreateDirectory(profile.ResolveManagedDirectory(folder));
    }

    internal static void ValidateRelative(string path, bool directory = false)
    {
        if (string.IsNullOrEmpty(path) || path.Length > 240 || path.Contains('\\') || path.StartsWith('/') || path.Any(char.IsControl))
            throw new InvalidDataException("Invalid relative path.");
        var value = directory && path.EndsWith('/') ? path[..^1] : path;
        foreach (var part in value.Split('/'))
        {
            var stem = part.Split('.')[0].TrimEnd(' ');
            if (part.Length == 0 || part is "." or ".." || part.EndsWith('.') || part.EndsWith(' ') || part.IndexOfAny(['<','>',':','"','|','?','*']) >= 0 ||
                stem.Equals("CON", StringComparison.OrdinalIgnoreCase) || stem.Equals("PRN", StringComparison.OrdinalIgnoreCase) ||
                stem.Equals("CONIN$", StringComparison.OrdinalIgnoreCase) || stem.Equals("CONOUT$", StringComparison.OrdinalIgnoreCase) ||
                stem.Equals("AUX", StringComparison.OrdinalIgnoreCase) || stem.Equals("NUL", StringComparison.OrdinalIgnoreCase) ||
                System.Text.RegularExpressions.Regex.IsMatch(stem, "^(COM|LPT)[1-9¹²³]$", System.Text.RegularExpressions.RegexOptions.IgnoreCase) ||
                part.Equals(".wzsync", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Unsafe path segment.");
        }
    }

    public static void ValidateFile(string path)
    {
        ValidateRelative(path);
        if (!(path.StartsWith("mods/", StringComparison.Ordinal) && path.Count(c => c == '/') == 1) && !Rules.Contains(path, StringComparer.Ordinal))
            throw new InvalidDataException("Path is outside client policy.");
    }

    internal static void ValidateRule(string rule)
    {
        ValidateRelative(rule, true);
        if (!Rules.Contains(rule, StringComparer.Ordinal) && !(rule.StartsWith("mods/", StringComparison.Ordinal) && !rule.EndsWith('/')))
            throw new InvalidDataException("Managed scope widens client policy.");
        if (rule != "mods/") ValidateFile(rule);
    }

    internal static bool Includes(IEnumerable<string> rules, string path) => rules.Any(rule => rule == path || rule == "mods/" && path.StartsWith("mods/", StringComparison.Ordinal));
}
