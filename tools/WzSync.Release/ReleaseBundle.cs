using WzSync.Core;

namespace WzSync.Release;

internal static class ReleaseBundle
{
    internal static int Validate(string directory, string tag, LauncherChannel? channel = null)
    {
        var root = new ProfilePaths(directory).Root;
        var inventory = new Dictionary<string, string>(StringComparer.Ordinal);
        var caseInsensitiveNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in Directory.EnumerateFileSystemEntries(root))
        {
            var name = Path.GetFileName(path);
            if ((File.GetAttributes(path) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0 ||
                !caseInsensitiveNames.Add(name))
                throw new InvalidDataException("Release input must contain only uniquely named regular files.");
            inventory.Add(name, path);
        }

        // One modpack (owner, 29.11.2026): releases ship Lite only, and a Full manifest is refused outright.
        if (inventory.ContainsKey("manifest-full.json") || inventory.ContainsKey("manifest-full.json.sha256"))
            throw new InvalidDataException("Releases ship the Lite pack only: remove manifest-full.json and its checksum.");
        var owned = new Dictionary<string, FileSnapshot>(StringComparer.Ordinal);
        foreach (var pack in new[] { PackChoice.Lite })
        {
            const string name = "manifest-lite.json";
            var manifest = ReleaseManifestClient.VerifyManifest(
                ReadSmallFile(Take(inventory, name), ManifestParser.MaximumBytes),
                ReadSmallFile(Take(inventory, name + ".sha256"), ReleaseManifestClient.MaximumChecksumBytes),
                pack, tag, channel);
            if (manifest.Files.IsEmpty) throw new InvalidDataException("A release pack has no managed files.");
            // Players' settings are theirs (owner, 30.11.2026): a release never ships or manages options.txt. New players
            // get the owner's options and keybinds from config/defaultoptions/ through the DefaultOptions mod.
            if (manifest.Managed.Contains("options.txt") || manifest.Files.Any(file => file.Path == "options.txt"))
                throw new InvalidDataException("Releases never ship options.txt: players keep their own settings.");
            foreach (var row in manifest.Files.Where(file => file.Source == "github"))
            {
                var extension = ManagedPolicy.AssetExtension(row.Path);
                // The launcher's policy already limits paths (and programs to pinned files, whose SHA-256 the parser
                // checked). On top: our jars are wz_* or approved pairs, and hosted resource packs, shaderpacks and
                // datapacks are approved pairs too. Configs, scripts and options are the pack's own files.
                var allowedExtension = row.Path.StartsWith("mods/", StringComparison.Ordinal)
                    ? extension == ".jar" && (row.Path.StartsWith("mods/wz_", StringComparison.Ordinal) || IsApprovedProjectJar(row.Path, row.Sha256))
                    : row.Path.StartsWith("resourcepacks/", StringComparison.Ordinal) || row.Path.StartsWith("shaderpacks/", StringComparison.Ordinal) ||
                      row.Path.StartsWith("datapacks/", StringComparison.Ordinal)
                        ? IsApprovedProjectJar(row.Path, row.Sha256)
                        : true;
                if (row.Availability != "download" || !allowedExtension)
                    throw new InvalidDataException("An owned asset has an unsupported managed path or availability.");
                // Empty files have no asset: GitHub refuses zero-byte uploads and the launcher creates them itself.
                if (row.Size == 0 && row.Sha256 == VerifiedDownloader.EmptySha256) continue;

                var asset = row.Sha256 + extension;
                var expected = new FileSnapshot(row.Size, row.Sha256);
                if (owned.TryGetValue(asset, out var recorded))
                {
                    if (recorded != expected) throw new InvalidDataException("Pack manifests disagree about an owned asset.");
                }
                else
                {
                    owned.Add(asset, expected);
                }
            }
        }

        var bundleCount = inventory.Count;
        if (bundleCount != owned.Count || !owned.Keys.All(inventory.ContainsKey))
            throw new InvalidDataException("The bundle must contain exactly the referenced owned assets.");
        foreach (var (name, expected) in owned)
        {
            var path = inventory[name];
            if (new FileInfo(path).Length != expected.Size || FileSnapshot.Capture(path) != expected)
                throw new InvalidDataException("An owned release asset failed its SHA-256 or byte-size check.");
        }
        return bundleCount;
    }

    // The project owner approved these exact builds for the public pack feed: approved-jars.tsv, compiled into this tool,
    // holds exact path and SHA-256 pairs only. No wildcards or version ranges.
    internal static bool IsApprovedProjectJar(string path, string sha256) => Approved.Value.Contains((path, sha256));

    private static readonly Lazy<HashSet<(string, string)>> Approved = new(() =>
    {
        using var stream = typeof(ReleaseBundle).Assembly.GetManifestResourceStream("approved-jars.tsv")
            ?? throw new InvalidDataException("The approved jar list is missing from the release tool.");
        using var reader = new StreamReader(stream);
        var pairs = new HashSet<(string, string)>();
        while (reader.ReadLine() is { } line)
        {
            if (line.Length == 0 || line.StartsWith('#')) continue;
            var cells = line.Split('\t');
            var ownJar = cells is [var jar, _] && jar.StartsWith("mods/", StringComparison.Ordinal) && jar.EndsWith(".jar", StringComparison.Ordinal);
            var ownPack = cells is [var pack, _] && (pack.StartsWith("resourcepacks/", StringComparison.Ordinal) ||
                pack.StartsWith("shaderpacks/", StringComparison.Ordinal) || pack.StartsWith("datapacks/", StringComparison.Ordinal));
            if (cells is not [var path, var hash] || !(ownJar || ownPack) ||
                path.Contains('*') || hash.Length != 64 || !hash.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f'))
                throw new InvalidDataException("approved-jars.tsv holds a line that isn't an exact path and SHA-256 pair.");
            pairs.Add((path, hash));
        }
        return pairs;
    });

    private static string Take(Dictionary<string, string> inventory, string name)
    {
        if (!inventory.Remove(name, out var path))
            throw new InvalidDataException($"The bundle is missing {name}.");
        return path;
    }

    private static byte[] ReadSmallFile(string path, int max)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length > max) throw new InvalidDataException("A manifest or checksum exceeds its size limit.");
        var bytes = new byte[(int)stream.Length];
        stream.ReadExactly(bytes);
        if (stream.ReadByte() != -1) throw new InvalidDataException("A release input changed during validation.");
        return bytes;
    }
}
