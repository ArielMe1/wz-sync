using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using WzSync.Core;

namespace WzSync.App;

/// <summary>One entry of optional-mods.json: a mod the player may turn off after installing.</summary>
/// <remarks>
/// kind "remove-jar": the jar(s) whose file name starts with JarPrefix move between mods/ and mods_disabled/.
/// kind "config": one key in one config file is set to On or Off; JarPrefix names the mod it belongs to.
/// </remarks>
internal sealed record OptionalMod(string Id, string Label, string Kind, string JarPrefix, string Disclaimer,
    string? File = null, string? Section = null, string? Key = null, string? On = null, string? Off = null);

internal enum OptionalState { NotInstalled, On, Off }

/// <summary>
/// Player-chosen extras (owner, 29.11.2026). The list is data (optional-mods.json), so new entries need no code.
/// A turned-off jar mod is also left out of every update plan, so the next update doesn't put it back.
/// </summary>
internal static class OptionalMods
{
    internal const string DisabledFolder = "mods_disabled";
    private static readonly Regex Id = new("^[a-z0-9][a-z0-9_.-]{1,63}$", RegexOptions.CultureInvariant);
    private static readonly Regex Prefix = new("^[A-Za-z0-9][A-Za-z0-9_.+-]{2,63}$", RegexOptions.CultureInvariant);
    private static readonly Regex ConfigPath = new("^config/[A-Za-z0-9_.-]+(/[A-Za-z0-9_.-]+)*\\.toml$", RegexOptions.CultureInvariant);
    private static readonly Regex Word = new("^[A-Za-z0-9_.-]{1,64}$", RegexOptions.CultureInvariant);

    internal static IReadOnlyList<OptionalMod> Load()
    {
        using var stream = typeof(OptionalMods).Assembly.GetManifestResourceStream("WzStandalone.optional-mods.json")
            ?? throw new InvalidDataException("The optional mod list is missing.");
        return Parse(stream);
    }

    internal static IReadOnlyList<OptionalMod> Parse(Stream json)
    {
        using var document = JsonDocument.Parse(json);
        if (document.RootElement.GetProperty("schema").GetInt32() != 1) throw new InvalidDataException("Unknown optional mod list schema.");
        var mods = new List<OptionalMod>();
        foreach (var row in document.RootElement.GetProperty("mods").EnumerateArray())
        {
            string? Text(string name) => row.TryGetProperty(name, out var value) ? value.GetString() : null;
            var mod = new OptionalMod(Text("id") ?? "", Text("label") ?? "", Text("kind") ?? "", Text("jarPrefix") ?? "",
                Text("disclaimer") ?? "", Text("file"), Text("section"), Text("key"), Text("on"), Text("off"));
            Validate(mod);
            if (mods.Any(existing => existing.Id == mod.Id)) throw new InvalidDataException($"Optional mod {mod.Id} is listed twice.");
            mods.Add(mod);
        }
        return mods;
    }

    private static void Validate(OptionalMod mod)
    {
        var ok = Id.IsMatch(mod.Id) && mod.Label.Length is > 0 and <= 60 && mod.Disclaimer.Length <= 200 && Prefix.IsMatch(mod.JarPrefix);
        ok &= mod.Kind switch
        {
            "remove-jar" => mod.File == null && mod.Key == null,
            "config" => mod.File != null && ConfigPath.IsMatch(mod.File) && !mod.File.Contains("..") &&
                        mod.Key != null && Word.IsMatch(mod.Key) && (mod.Section == null || Word.IsMatch(mod.Section)) &&
                        mod.On != null && Word.IsMatch(mod.On) && mod.Off != null && Word.IsMatch(mod.Off) && mod.On != mod.Off,
            _ => false
        };
        if (!ok) throw new InvalidDataException($"Optional mod entry \"{mod.Id}\" is invalid.");
    }

    internal static bool Matches(OptionalMod mod, string fileName) =>
        fileName.StartsWith(mod.JarPrefix, StringComparison.OrdinalIgnoreCase) && fileName.EndsWith(".jar", StringComparison.OrdinalIgnoreCase);

    /// <summary>Leaves turned-off jar mods out of a release manifest, so a check never adds them back. Only narrows it.</summary>
    internal static SyncManifest Filter(SyncManifest manifest, IEnumerable<OptionalMod> off)
    {
        var removed = off.Where(mod => mod.Kind == "remove-jar").ToArray();
        if (removed.Length == 0) return manifest;
        return manifest.Without(file => file.Path.StartsWith("mods/", StringComparison.Ordinal) &&
            removed.Any(mod => Matches(mod, file.Path["mods/".Length..])));
    }

    internal static OptionalState State(ProfilePaths install, OptionalMod mod)
    {
        var active = Jars(install, "mods", mod).Any();
        if (mod.Kind == "remove-jar")
            return active ? OptionalState.On : Jars(install, DisabledFolder, mod).Any() ? OptionalState.Off : OptionalState.NotInstalled;
        if (!active) return OptionalState.NotInstalled;
        var path = ConfigFile(install, mod);
        if (!File.Exists(path)) return OptionalState.On;
        return ReadTomlValue(File.ReadAllText(path), mod.Section, mod.Key!) == mod.Off ? OptionalState.Off : OptionalState.On;
    }

    /// <summary>Turns one optional mod on or off. Minecraft must be closed, because a running game locks its jars.</summary>
    internal static void SetEnabled(ProfilePaths install, OptionalMod mod, bool on, bool checkGameClosed = true)
    {
        if (checkGameClosed && Process.GetProcessesByName("javaw").Length > 0)
            throw new InvalidDataException("Close Minecraft first, then change optional mods.");
        install.CheckRoot();
        if (mod.Kind == "config")
        {
            var path = ConfigFile(install, mod);
            var text = File.Exists(path) ? File.ReadAllText(path) : "";
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, SetTomlValue(text, mod.Section, mod.Key!, on ? mod.On! : mod.Off!), new UTF8Encoding(false));
            return;
        }
        var (from, to) = on ? (DisabledFolder, "mods") : ("mods", DisabledFolder);
        var target = SafeFolder(install, to, create: true);
        foreach (var jar in Jars(install, from, mod))
        {
            var destination = Path.Combine(target, jar.Name);
            if (on && File.Exists(destination)) { jar.Delete(); continue; }   // already back in mods/
            File.Move(jar.FullName, destination, overwrite: true);
        }
    }

    private static IEnumerable<FileInfo> Jars(ProfilePaths install, string folder, OptionalMod mod)
    {
        var path = SafeFolder(install, folder, create: false);
        if (!Directory.Exists(path)) return [];
        return new DirectoryInfo(path).EnumerateFiles("*.jar")
            .Where(file => Matches(mod, file.Name) && (file.Attributes & FileAttributes.ReparsePoint) == 0).ToArray();
    }

    private static string SafeFolder(ProfilePaths install, string name, bool create)
    {
        var path = Path.Combine(install.Root, name);
        if (Directory.Exists(path) && (new DirectoryInfo(path).Attributes & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException($"The {name} folder is a link, which the launcher doesn't follow.");
        if (create) Directory.CreateDirectory(path);
        return path;
    }

    private static string ConfigFile(ProfilePaths install, OptionalMod mod)
    {
        var path = Path.GetFullPath(Path.Combine(install.Root, mod.File!.Replace('/', Path.DirectorySeparatorChar)));
        if (!path.StartsWith(install.Root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("An optional mod config path leaves the install.");
        if (File.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("An optional mod config file is a link, which the launcher doesn't follow.");
        return path;
    }

    // ---- minimal TOML editing: one key in one [section]; everything else is kept byte for byte
    private static (int Start, int End) SectionRange(string[] lines, string? section)
    {
        if (section == null) { var end = Array.FindIndex(lines, line => line.TrimStart().StartsWith('[')); return (0, end < 0 ? lines.Length : end); }
        var start = Array.FindIndex(lines, line => line.Trim() == $"[{section}]");
        if (start < 0) return (-1, -1);
        var next = Array.FindIndex(lines, start + 1, line => line.TrimStart().StartsWith('['));
        return (start + 1, next < 0 ? lines.Length : next);
    }

    private static int KeyLine(string[] lines, (int Start, int End) range, string key)
    {
        for (var i = range.Start; i >= 0 && i < range.End; i++)
            if (Regex.IsMatch(lines[i], $"^\\s*{Regex.Escape(key)}\\s*=")) return i;
        return -1;
    }

    internal static string? ReadTomlValue(string text, string? section, string key)
    {
        var lines = text.Split('\n');
        var line = KeyLine(lines, SectionRange(lines, section), key);
        return line < 0 ? null : lines[line][(lines[line].IndexOf('=') + 1)..].Split('#')[0].Trim().TrimEnd('\r');
    }

    internal static string SetTomlValue(string text, string? section, string key, string value)
    {
        var newline = text.Contains("\r\n") ? "\r\n" : "\n";
        var lines = text.Split('\n');
        var range = SectionRange(lines, section);
        var index = KeyLine(lines, range, key);
        if (index >= 0)
        {
            var line = lines[index];
            var cr = line.EndsWith('\r') ? "\r" : "";
            lines[index] = line[..(line.IndexOf('=') + 1)] + " " + value + cr;
            return string.Join('\n', lines);
        }
        var indent = "\t";
        if (range.Start < 0)
            return text + (text.Length == 0 || text.EndsWith('\n') ? "" : newline) + $"[{section}]{newline}{indent}{key} = {value}{newline}";
        var list = lines.ToList();
        list.Insert(range.Start, $"{indent}{key} = {value}" + (newline == "\r\n" ? "\r" : ""));
        return string.Join('\n', list);
    }
}
