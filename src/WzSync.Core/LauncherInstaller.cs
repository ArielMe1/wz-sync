namespace WzSync.Core;

/// <summary>
/// Replaces the running launcher with a verified download. Windows lets a running executable be renamed,
/// so the current file moves aside to <c>.old</c> and the new file takes its name. The next start removes <c>.old</c>.
/// </summary>
public static class LauncherInstaller
{
    public static string StagedPath(string launcher) => launcher + ".new";
    public static string PreviousPath(string launcher) => launcher + ".old";

    public static void Install(string launcher, string staged, string expectedSha256)
    {
        RequireRegularFile(launcher);
        RequireRegularFile(staged);
        if (ReleaseManifestClient.HashFile(staged) != expectedSha256)
            throw new InvalidDataException("The staged launcher failed its SHA-256 check.");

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

    /// <summary>Removes files left by an earlier update. Failures are ignored and retried on a later start.</summary>
    public static void CleanUp(string launcher)
    {
        foreach (var leftover in new[] { PreviousPath(launcher), StagedPath(launcher) })
        {
            try
            {
                var info = new FileInfo(leftover);
                if (info.Exists && (info.Attributes & FileAttributes.ReparsePoint) == 0) info.Delete();
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    private static void RequireRegularFile(string path)
    {
        var info = new FileInfo(path);
        if (!info.Exists || (info.Attributes & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0)
            throw new InvalidDataException("The launcher file is missing or is not a regular file.");
    }
}
