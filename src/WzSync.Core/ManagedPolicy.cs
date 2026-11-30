

namespace WzSync.Core;

public static class ManagedPolicy
{
    /// <summary>
    /// Tools pack mods run (ffmpeg, ffprobe, yt-dlp), as exact path and SHA-256 pairs fixed in the launcher
    /// (pinned-files.tsv). A manifest can ship them, never change them.
    /// </summary>
    public static IReadOnlyDictionary<string, string> PinnedFiles { get; } = LoadPinnedFiles();

    /// <summary>Empty folders pack mods expect; the launcher creates them in an install.</summary>
    public static IReadOnlyList<string> PackFolders { get; } = Array.AsReadOnly(new[] { "vista_web_content_cache", "datapacks" });

    // The pack is the owner's CurseForge export (owner, 29.11.2026: "I want these releases to match!").

    /// <summary>Folders the pack owns: a release can scope one whole, so files it no longer has are removed.</summary>
    public static IReadOnlyList<string> OwnedFolders { get; } = Array.AsReadOnly(new[] { "mods/", "config/", "kubejs/" });

    /// <summary>Folders where a release lists exact files only; whatever else a player keeps there is never touched.</summary>
    public static IReadOnlyList<string> ListedFolders { get; } =
        Array.AsReadOnly(new[] { "resourcepacks/", "shaderpacks/", "datapacks/", ".analoglib/", "vista_ffmpeg_bin/" });

    /// <summary>Single files outside those folders that a release may ship. options.txt stays here only so earlier
    /// releases and their backups still read: releases no longer ship it (the release validator refuses it).</summary>
    public static IReadOnlyList<string> ListedFiles { get; } =
        Array.AsReadOnly(new[] { "options.txt", "vista_ffmpeg_sources.json", "diorama/config.json" });

    /// <summary>A player's own copy is never overwritten or removed, even by an earlier release that still listed it.
    /// (Owner, 30.11.2026: players' settings are theirs. New players get the owner's options and keybinds from
    /// config/defaultoptions/, which the DefaultOptions mod copies only when options.txt is missing; those files update
    /// like any other config.)</summary>
    public static IReadOnlyList<string> SeedOnly { get; } = Array.AsReadOnly(new[] { "options.txt" });

    /// <summary>Every rule a manifest may use, for reference: owned folders, listed folders and listed files.</summary>
    public static IReadOnlyList<string> Rules { get; } =
        Array.AsReadOnly(OwnedFolders.Concat(ListedFolders).Concat(ListedFiles).ToArray());

    // Never shipped and never touched, same as the player zips: runtime caches every PC rebuilds, backups, private files.
    private static readonly string[] ExcludedFolders = ["config/livinghorizon/", "config/QuantifiedAPI/cache/"];
    private static readonly string[] PrivateNames =
        ["servers.dat", "servers.dat_old", "usercache.json", "usernamecache.json", "launcher_accounts.json", "local.env"];
    private static readonly System.Text.RegularExpressions.Regex BackupName =
        new(@"\.(bak|old|orig)([_\-.\d]|$)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
    // Programs only ever ship as pinned files.
    private static readonly string[] ProgramExtensions =
        [".exe", ".dll", ".com", ".bat", ".cmd", ".ps1", ".vbs", ".vbe", ".jse", ".wsf", ".wsh", ".scr", ".msi", ".msp", ".lnk", ".cpl", ".hta", ".msc", ".sys", ".pif", ".reg"];

    // The pack's default server list (DefaultOptions copies it into a new game folder once): only the W&Z server.
    private const string DefaultServerList = "config/defaultoptions/servers.dat";

    public static bool IsExcluded(string path) =>
        ExcludedFolders.Any(folder => path.StartsWith(folder, StringComparison.OrdinalIgnoreCase)) || BackupName.IsMatch(path) ||
        path != DefaultServerList && PrivateNames.Contains(path[(path.LastIndexOf('/') + 1)..], StringComparer.OrdinalIgnoreCase);

    /// <summary>A release asset is named SHA-256 + this: the file's extension when it's plain letters, digits, _ or -, else nothing.</summary>
    public static string AssetExtension(string path)
    {
        var extension = Path.GetExtension(path);
        return System.Text.RegularExpressions.Regex.IsMatch(extension, "^\\.[A-Za-z0-9_-]{1,32}\\z") ? extension : "";
    }

    public static bool IsSeedOnly(string path) =>
        SeedOnly.Any(rule => rule.EndsWith('/') ? path.StartsWith(rule, StringComparison.Ordinal) : path == rule);

    internal static bool IsProgram(string path) =>
        ProgramExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    internal static bool IsAllowed(string path)
    {
        try { ValidateFile(path); return true; }
        catch (InvalidDataException) { return false; }
    }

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
        var allowed = path.StartsWith("mods/", StringComparison.Ordinal)
            ? path.Count(c => c == '/') == 1
            : OwnedFolders.Concat(ListedFolders).Any(folder => path.StartsWith(folder, StringComparison.Ordinal)) ||
              ListedFiles.Contains(path, StringComparer.Ordinal);
        if (!allowed || IsExcluded(path))
            throw new InvalidDataException("Path is outside client policy.");
        if (IsProgram(path) && !PinnedFiles.ContainsKey(path))
            throw new InvalidDataException("A program can only ship as a file pinned in the launcher.");
    }

    internal static void ValidateRule(string rule)
    {
        ValidateRelative(rule, true);
        if (OwnedFolders.Contains(rule, StringComparer.Ordinal)) return;
        if (rule.EndsWith('/')) throw new InvalidDataException("Managed scope widens client policy.");
        ValidateFile(rule);
    }

    internal static bool Includes(IEnumerable<string> rules, string path) => rules.Any(rule =>
        rule == path || OwnedFolders.Contains(rule, StringComparer.Ordinal) && path.StartsWith(rule, StringComparison.Ordinal));
}
