using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace WzStandalone;

/// <summary>
/// Everything that differs between Windows, macOS and Linux: where the official Minecraft Launcher keeps its folder and
/// its Java, what its processes are called and how it is opened. On Windows every value is the one the launcher used
/// before it ran anywhere else, so existing installs and settings are found where they always were.
/// </summary>
internal static class GamePlatform
{
    internal enum Kind { Windows, MacOS, Linux }

    internal static Kind Current =>
        OperatingSystem.IsWindows() ? Kind.Windows : OperatingSystem.IsMacOS() ? Kind.MacOS : Kind.Linux;

    /// <summary>Settings, caches and the default install folder: %LOCALAPPDATA% on Windows,
    /// ~/Library/Application Support on macOS and ~/.local/share on Linux (all from .NET's LocalApplicationData).</summary>
    internal static string LocalAppData => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

    private static string Home => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    /// <summary>The official launcher's Minecraft folder.</summary>
    internal static string MinecraftRoot => MinecraftRootFor(Current, Home,
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), Directory.Exists);

    internal static string MinecraftRootFor(Kind kind, string home, string roamingAppData, Func<string, bool> exists)
    {
        switch (kind)
        {
            case Kind.Windows:
                return Path.Combine(roamingAppData, ".minecraft");
            case Kind.MacOS:
                return Path.Combine(home, "Library", "Application Support", "minecraft");
            default:
                // The Flatpak launcher keeps its folder in its sandbox; the .deb, tarball and AUR ones in ~/.minecraft.
                var classic = Path.Combine(home, ".minecraft");
                var flatpak = Path.Combine(home, ".var", "app", "com.mojang.Minecraft", ".minecraft");
                return !exists(classic) && exists(flatpak) ? flatpak : classic;
        }
    }

    /// <summary>The Java 21 the official launcher downloads for 1.21.1, wherever this platform's launcher keeps it.</summary>
    internal static IReadOnlyList<string> LauncherJavaCandidates(Kind kind, string minecraftRoot, string localAppData, Architecture architecture)
    {
        const string runtime = "java-runtime-delta";
        string Under(string root, string os, params string[] rest) =>
            Path.Combine([root, "runtime", runtime, os, runtime, .. rest]);
        switch (kind)
        {
            case Kind.Windows:
                string[] tail = ["bin", "javaw.exe"];
                var store = Path.Combine(localAppData, "Packages", "Microsoft.4297127D64EC6_8wekyb3d8bbwe", "LocalCache", "Local");
                return [Under(store, "windows-x64", tail), Under(minecraftRoot, "windows-x64", tail)];
            case Kind.MacOS:
                var os = architecture == Architecture.Arm64 ? "mac-os-arm64" : "mac-os";
                return [Under(minecraftRoot, os, "jre.bundle", "Contents", "Home", "bin", "java"), Under(minecraftRoot, os, "bin", "java")];
            default:
                return [Under(minecraftRoot, "linux", "bin", "java")];
        }
    }

    internal static string? FindLauncherJava() =>
        LauncherJavaCandidates(Current, MinecraftRoot, LocalAppData, RuntimeInformation.OSArchitecture).FirstOrDefault(File.Exists);

    /// <summary>A Java 21 installed the usual way on macOS (Temurin, Zulu, Oracle: /Library/Java/JavaVirtualMachines) or
    /// Linux (/usr/lib/jvm), or JAVA_HOME: a Java home whose release file says JAVA_VERSION="21…". Windows keeps asking.</summary>
    internal static string? FindSystemJava21() =>
        SystemJavaHomes(Current, Home, Environment.GetEnvironmentVariable("JAVA_HOME")).Select(Java21In).FirstOrDefault(java => java != null);

    internal static IEnumerable<string> SystemJavaHomes(Kind kind, string home, string? javaHome)
    {
        if (kind == Kind.Windows) yield break;
        if (!string.IsNullOrEmpty(javaHome)) yield return javaHome;
        string[] roots = kind == Kind.MacOS
            ? ["/Library/Java/JavaVirtualMachines", Path.Combine(home, "Library", "Java", "JavaVirtualMachines")]
            : ["/usr/lib/jvm", "/usr/lib64/jvm", "/opt/java", Path.Combine(home, ".jdks")];
        foreach (var root in roots)
        {
            string[] homes;
            try { homes = Directory.Exists(root) ? Directory.GetDirectories(root).Order(StringComparer.Ordinal).ToArray() : []; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { continue; }
            foreach (var candidate in homes)
                yield return kind == Kind.MacOS && Directory.Exists(Path.Combine(candidate, "Contents", "Home"))
                    ? Path.Combine(candidate, "Contents", "Home") : candidate;
        }
    }

    /// <summary>bin/java of a Java home whose release file says it is Java 21, else null.</summary>
    internal static string? Java21In(string javaHome)
    {
        try
        {
            var release = Path.Combine(javaHome, "release");
            var java = Path.Combine(javaHome, "bin", "java");
            if (!File.Exists(release) || !File.Exists(java)) return null;
            return File.ReadLines(release).Any(line => line.StartsWith("JAVA_VERSION=\"21", StringComparison.Ordinal)) ? java : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>Java's file names on this platform, for the "choose Java 21 yourself" picker and its check.</summary>
    internal static IReadOnlyList<string> JavaFileNames =>
        Current == Kind.Windows ? ["java.exe", "javaw.exe"] : ["java"];

    /// <summary>The running game: Minecraft runs under javaw on Windows and under java elsewhere.</summary>
    internal static bool GameRunning() => AnyRunning(Current == Kind.Windows ? ["javaw"] : ["java"]);

    /// <summary>The official launcher's own process (it rewrites its profile file on exit, so setup waits for it to close).</summary>
    internal static bool LauncherRunning() => AnyRunning(Current switch
    {
        Kind.Windows => ["MinecraftLauncher"],
        Kind.MacOS => ["launcher", "Minecraft Launcher"],
        _ => ["minecraft-launcher"]
    });

    private static bool AnyRunning(IEnumerable<string> names)
    {
        foreach (var name in names)
        {
            var running = Process.GetProcessesByName(name);
            try { if (running.Length != 0) return true; }
            finally { foreach (var process in running) process.Dispose(); }
        }
        return false;
    }

    /// <summary>Opens the official Minecraft Launcher. Throws InvalidDataException with a player-facing reason when it can't.</summary>
    internal static void OpenOfficialLauncher()
    {
        switch (Current)
        {
            case Kind.Windows:
                var explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
                Run(explorer, @"shell:AppsFolder\Microsoft.4297127D64EC6_8wekyb3d8bbwe!Minecraft");
                return;
            case Kind.MacOS:
                // The launcher's bundle identifier, so a renamed or moved Minecraft.app is still found.
                if (!TryRun("/usr/bin/open", "-b", "com.mojang.minecraftlauncher") && !TryRun("/usr/bin/open", "-a", "Minecraft"))
                    throw new InvalidDataException("Open the Minecraft Launcher yourself and select the Wars & Zombies profile.");
                return;
            default:
                if (FindOnPath("minecraft-launcher") is { } launcher) { Run(launcher); return; }
                if (FindOnPath("flatpak") is { } flatpak && TryRun(flatpak, "run", "com.mojang.Minecraft")) return;
                throw new InvalidDataException("Open the Minecraft Launcher yourself and select the Wars & Zombies profile.");
        }
    }

    private static void Run(string file, params string[] arguments)
    {
        var start = new ProcessStartInfo(file) { UseShellExecute = false };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        using (Process.Start(start)) { }
    }

    private static bool TryRun(string file, params string[] arguments)
    {
        try
        {
            var start = new ProcessStartInfo(file) { UseShellExecute = false };
            foreach (var argument in arguments) start.ArgumentList.Add(argument);
            using var process = Process.Start(start);
            if (process == null) return false;
            // open and flatpak hand over and exit; a non-zero exit means the app wasn't found.
            return !process.WaitForExit(5000) || process.ExitCode == 0;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { return false; }
    }

    private static string? FindOnPath(string name) =>
        (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Select(folder => Path.Combine(folder, name)).FirstOrDefault(File.Exists);

    /// <summary>The words players see for "the operating system", in places that used to say Windows.</summary>
    internal static string SystemName => Current switch { Kind.Windows => "Windows", Kind.MacOS => "macOS", _ => "Linux" };
}
