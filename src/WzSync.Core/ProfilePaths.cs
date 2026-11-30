namespace WzSync.Core;

public sealed class ProfilePaths
{
    public string Root { get; }
    public ProfilePaths(string root)
    {
        var full=Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        Root=OperatingSystem.IsWindows() ? full : AtRealParent(full);
        CheckRoot();
    }

    /// <summary>macOS and Linux keep system folders behind links: /var is /private/var on macOS (temp and app folders live
    /// there), and /home is /var/home on Fedora Atomic and Bazzite. The folders above the chosen one are taken at their real
    /// location; the chosen folder itself and everything inside it may still not be a link (CheckRoot, Resolve).
    /// Windows is unchanged.</summary>
    internal static string AtRealParent(string path)
    {
        var parent=Path.GetDirectoryName(path);
        return parent==null ? path : Path.Combine(RealDirectory(parent),Path.GetFileName(path));
    }

    // What realpath(3) does, one link at a time: a link's text is walked from the link's folder (or from / when absolute),
    // so links inside a link's target are followed too. A missing folder is left as given; the caller's checks refuse it.
    private static string RealDirectory(string directory)
    {
        var current=Path.GetPathRoot(directory)!;
        var pending=new Queue<string>(directory[current.Length..].Split('/',StringSplitOptions.RemoveEmptyEntries));
        for(var links=0; pending.TryDequeue(out var part);)
        {
            if(part==".") continue;
            if(part=="..") { current=Path.GetDirectoryName(current) ?? current; continue; }
            var next=Path.Combine(current,part);
            string? link;
            try { link=new DirectoryInfo(next).LinkTarget; }
            catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) { return directory; }
            if(link==null) { current=next; continue; }
            if(++links>40) throw new InvalidDataException("Too many links in the folder path.");
            if(link.StartsWith('/')) current="/";
            pending=new Queue<string>(link.Split('/',StringSplitOptions.RemoveEmptyEntries).Concat(pending));
        }
        return current;
    }
    public void CheckRoot()
    {
        CheckAncestors(Root);
        if(!Directory.Exists(Root)) throw new InvalidDataException("Profile root must exist.");
    }
    public string ResolveManaged(string relative)
    {
        ManagedPolicy.ValidateFile(relative);
        return Resolve(relative);
    }
    public string? GetExistingLogDirectory()
    {
        var directory=Resolve(".wzsync");
        return Directory.Exists(directory) ? directory : null;
    }

    public Stream OpenSyncLog(string fileName)
    {
        ManagedPolicy.ValidateRelative(fileName);
        if(fileName.Contains('/') || !fileName.StartsWith("sync-",StringComparison.Ordinal) ||
            !fileName.EndsWith(".log",StringComparison.Ordinal))
            throw new InvalidDataException("Not a sync log name.");
        return new FileStream(ResolveState(fileName),FileMode.Open,FileAccess.Read,FileShare.ReadWrite);
    }

    internal string ResolveState(string relative)
    {
        ManagedPolicy.ValidateRelative(relative);
        return Resolve(".wzsync/"+relative);
    }
    internal string ResolveManagedDirectory(string relative)
    {
        if(!ManagedPolicy.OwnedFolders.Contains(relative+"/") && !ManagedPolicy.PackFolders.Contains(relative))
            throw new InvalidDataException("Unapproved managed directory.");
        return Resolve(relative);
    }
    private string Resolve(string relative)
    {
        CheckRoot();
        var current=Root;
        foreach(var part in relative.Split('/'))
        {
            if(File.Exists(current)) throw new InvalidDataException("File used as path parent.");
            var matches=Directory.Exists(current)
                ? Directory.EnumerateFileSystemEntries(current).Select(Path.GetFileName).Where(n=>string.Equals(n,part,StringComparison.OrdinalIgnoreCase)).ToArray()
                : [];
            if(matches.Length>1 || matches.Length==1 && matches[0]!=part) throw new InvalidDataException("Ambiguous local path casing.");
            current=Path.Combine(current,part);
            if(CheckEntry(current) && matches.Length==0) throw new InvalidDataException("Existing path does not use its directory entry name.");
        }
        return current;
    }
    internal static void CheckAncestors(string path)
    {
        var current=Path.GetPathRoot(path)!;
        CheckEntry(current);
        foreach(var part in path[current.Length..].Split(Path.DirectorySeparatorChar,StringSplitOptions.RemoveEmptyEntries))
        {
            current=Path.Combine(current,part);
            CheckEntry(current);
        }
    }
    private static bool CheckEntry(string path)
    {
        try
        {
            if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0) throw new InvalidDataException("Reparse points are forbidden.");
            return true;
        }
        catch(FileNotFoundException) { return false; }
        catch(DirectoryNotFoundException) { return false; }
    }
}
