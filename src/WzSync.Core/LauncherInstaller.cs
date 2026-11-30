using System.IO.Compression;

namespace WzSync.Core;

/// <summary>
/// Replaces the running launcher with a verified download. Windows, macOS and Linux all let a running program be
/// renamed, so the current one moves aside to <c>.old</c> and the new one takes its name. The next start removes <c>.old</c>.
/// On Windows and Linux that is one file; on macOS it is the app bundle (a folder), unpacked from the verified zip.
/// </summary>
public static class LauncherInstaller
{
    /// <summary>Bundles larger than this when unpacked are refused (the zip itself is capped by the download).</summary>
    public const long MaximumBundleBytes = 1024L * 1024 * 1024;

    public static string StagedPath(string launcher) => launcher + ".new";
    public static string PreviousPath(string launcher) => launcher + ".old";
    /// <summary>Where a macOS bundle zip is downloaded to before it is checked and unpacked.</summary>
    public static string DownloadPath(string launcher) => launcher + ".download";

    public static void Install(string launcher, string staged, string expectedSha256)
    {
        RequireRegularFile(launcher);
        RequireRegularFile(staged);
        if (ReleaseManifestClient.HashFile(staged) != expectedSha256)
            throw new InvalidDataException("The staged launcher failed its SHA-256 check.");
        // On Linux the new file must be runnable like the one it replaces.
        if (!OperatingSystem.IsWindows())
            File.SetUnixFileMode(staged, File.GetUnixFileMode(launcher) | UnixFileMode.UserRead | UnixFileMode.UserExecute);

        var previous = PreviousPath(launcher);
        File.Move(launcher, previous, overwrite: true);
        try
        {
            File.Move(staged, launcher);
        }
        catch
        {
            File.Move(previous, launcher);
            throw;
        }
    }

    /// <summary>
    /// macOS: checks the downloaded zip, unpacks it next to the running bundle, checks the program inside, then swaps the
    /// bundles. If anything fails the running bundle stays as it was.
    /// </summary>
    public static void InstallBundle(string bundle, string stagedZip, LauncherRelease release)
    {
        if (!Directory.Exists(bundle) || (new DirectoryInfo(bundle).Attributes & FileAttributes.ReparsePoint) != 0 ||
            !bundle.EndsWith(".app", StringComparison.Ordinal))
            throw new InvalidDataException("The launcher is not running from its app bundle.");
        if (release.ExecutableSha256 is not { } executableSha)
            throw new InvalidDataException("The launcher release has no program checksum.");
        RequireRegularFile(stagedZip);
        if (ReleaseManifestClient.HashFile(stagedZip) != release.Sha256)
            throw new InvalidDataException("The staged launcher failed its SHA-256 check.");

        var unpacked = StagedPath(bundle);
        DeleteDirectory(unpacked);
        try
        {
            Unpack(stagedZip, unpacked);
            var program = Path.Combine(unpacked, "Contents", "MacOS", ReleaseManifestClient.BundleExecutable);
            RequireRegularFile(program);
            if (ReleaseManifestClient.HashFile(program) != executableSha)
                throw new InvalidDataException("The launcher in the download failed its SHA-256 check.");
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(program, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute |
                UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
        }
        catch
        {
            DeleteDirectory(unpacked);
            throw;
        }

        var previous = PreviousPath(bundle);
        DeleteDirectory(previous);
        Directory.Move(bundle, previous);
        try
        {
            Directory.Move(unpacked, bundle);
        }
        catch
        {
            Directory.Move(previous, bundle);
            throw;
        }
        File.Delete(stagedZip);
    }

    /// <summary>
    /// Unpacks the bundle zip into <paramref name="destination"/>. The zip holds exactly one top folder, the .app bundle
    /// (its name may differ from the installed one, which a player may have renamed); every entry must stay inside it,
    /// and the unpacked size is capped.
    /// </summary>
    private static void Unpack(string zip, string destination)
    {
        using var archive = ZipFile.OpenRead(zip);
        long total = 0;
        var root = Path.GetFullPath(destination) + Path.DirectorySeparatorChar;
        var first = archive.Entries.FirstOrDefault()?.FullName.Replace('\\', '/') ?? "";
        var bundleName = first.Contains('/') ? first[..first.IndexOf('/')] : "";
        if (bundleName.Length <= 4 || !bundleName.EndsWith(".app", StringComparison.Ordinal))
            throw new InvalidDataException("The launcher download holds no app bundle.");
        foreach (var entry in archive.Entries)
        {
            var name = entry.FullName.Replace('\\', '/');
            if (!name.StartsWith(bundleName + "/", StringComparison.Ordinal))
                throw new InvalidDataException("The launcher download holds files outside its app bundle.");
            var relative = name[(bundleName.Length + 1)..];
            if (relative.Length == 0) continue;
            var target = Path.GetFullPath(Path.Combine(destination, relative));
            if (!target.StartsWith(root, StringComparison.Ordinal))
                throw new InvalidDataException("The launcher download holds a path outside its app bundle.");
            total += entry.Length;
            if (total > MaximumBundleBytes) throw new InvalidDataException("The launcher download exceeds its size limit.");
            if (name.EndsWith('/')) { Directory.CreateDirectory(target); continue; }
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            entry.ExtractToFile(target, overwrite: false);
        }
    }

    /// <summary>Removes files left by an earlier update. Failures are ignored and retried on a later start.</summary>
    public static void CleanUp(string launcher)
    {
        foreach (var leftover in new[] { PreviousPath(launcher), StagedPath(launcher), DownloadPath(launcher) })
        {
            try
            {
                var info = new FileInfo(leftover);
                if (info.Exists && (info.Attributes & FileAttributes.ReparsePoint) == 0) info.Delete();
                else DeleteDirectory(leftover);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    private static void DeleteDirectory(string path)
    {
        var info = new DirectoryInfo(path);
        if (!info.Exists) return;
        // A link is removed as a link, never followed.
        if ((info.Attributes & FileAttributes.ReparsePoint) != 0) { info.Delete(); return; }
        info.Delete(recursive: true);
    }

    private static void RequireRegularFile(string path)
    {
        var info = new FileInfo(path);
        if (!info.Exists || (info.Attributes & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0)
            throw new InvalidDataException("The launcher file is missing or is not a regular file.");
    }
}
