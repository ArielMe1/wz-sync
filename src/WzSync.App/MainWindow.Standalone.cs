using System.IO;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using WzStandalone;
using WzSync.Core;

namespace WzSync.App;

// Standalone only (owner, 28.11.2026): the launcher installs the pack in its own folder and plays it through the
// official Minecraft Launcher, which keeps the Microsoft sign-in. No CurseForge.
public partial class MainWindow
{
    private async void ChangeFolder_Click(object? sender, RoutedEventArgs args)
    {
        if (operation != null) return;
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Choose an empty folder for Wars & Zombies, or an existing install",
            SuggestedStartLocation = await StorageProvider.TryGetFolderFromPathAsync(
                Directory.Exists(installRoot) ? installRoot : GameInstall.LocalAppData)
        });
        if (folders.Count == 0 || folders[0].TryGetLocalPath() is not { } chosen) return;
        if (!GameInstall.IsInstalled(chosen) && Directory.EnumerateFileSystemEntries(chosen).Any())
        {
            Inform("Choose an empty folder, or a folder that already has a Wars & Zombies install.");
            return;
        }
        installRoot = chosen;
        settings = settings with { InstallPath = chosen };
        SaveSettings();
        SelectInstall();
        packChanges = -1;
        lastPlan = null;
        ShowHome();
        _ = CheckEverythingAsync(automatic: false);
    }

    /// <summary>Install: check the release can install from scratch, create the folder, install NeoForge, then review every file.</summary>
    private async Task InstallAsync()
    {
        if (!HasLauncher)
        {
            ShowStatus("The Minecraft Launcher is needed.", "Install the official Minecraft Launcher, open it once and sign in, then try again.",
                null, null, null, "Back", ShowHome, isError: true);
            return;
        }
        // 1. The release must carry the whole pack, or nothing is created.
        var ready = false;
        await RunOperationAsync(Step.Install, "Installing Wars & Zombies", "Reading the latest release.", true, async token =>
        {
            var manifest = await fetch(GameInstall.Pack, token);
            lastManifest = manifest;
            if (!GameInstall.CanInstallFrom(manifest))
                throw new InvalidDataException($"Release {manifest.Version} can update an install, but it doesn’t carry the whole pack yet. " +
                    "The server team needs to publish a full-pack release before the launcher can install from scratch.");
            ready = true;
        });
        if (!ready) return;
        // 2. Java 21 for NeoForge's installer (packed in the launcher), only when NeoForge is missing.
        string? java = null;
        if (!HasLoader && (java = await FindOrPickJavaAsync()) == null) return;
        // 3. Folder, NeoForge, then the review of every file to download.
        await RunOperationAsync(Step.Install, "Installing Wars & Zombies", "Creating the install folder.", true, async token =>
        {
            await Task.Run(() => GameInstall.Prepare(installRoot), token);
            settings = settings with { InstallPath = installRoot };
            SaveSettings();
            if (java != null) await InstallLoaderAsync(java, token);
            SelectInstall();
            var plan = await session.CheckAsync(token);
            RecordPlan(plan);
            ShowSyncReview(plan);
        });
    }

    // Java 21 for NeoForge's installer: the one packed in this launcher (every release build), else the Minecraft
    // Launcher's, the one the player chose before, or one installed the usual way on macOS/Linux. Only then ask.
    private async Task<string?> FindOrPickJavaAsync()
    {
        string? java = null;
        try { java = await Task.Run(BundledJava.Ensure); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            Inform($"Couldn't unpack the launcher's own Java 21 ({ex.Message}). Looking for another one.");
        }
        java ??= GameInstall.FindLauncherJava()
            ?? (settings.JavaPath is { } chosen && File.Exists(chosen) ? chosen : null)
            ?? GamePlatform.FindSystemJava21();
        if (java != null) return java;
        await Dialogs.InformAsync(this, "Open the official Minecraft Launcher and start Minecraft 1.21.1 once, so it downloads Java 21. Or choose Java 21 yourself on the next screen.");
        var names = GamePlatform.JavaFileNames;
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = $"Choose Java 21 ({string.Join(" or ", names)})", AllowMultiple = false,
            // macOS and Linux name it plain "java", with no extension a file filter could match.
            FileTypeFilter = OperatingSystem.IsWindows() ? [new FilePickerFileType("Java executable") { Patterns = names.ToArray() }] : null
        });
        if (files.Count == 0 || files[0].TryGetLocalPath() is not { } picked) return null;
        settings = settings with { JavaPath = picked };
        SaveSettings();
        return picked;
    }

    private static string LoaderFolder => Path.Combine(StandaloneSetup.OfficialRoot, "versions", LiteInstance.LoaderVersion);

    // NeoForge's own installer, without its window, into the official launcher's Minecraft folder. Install and Play both
    // run it when NeoForge is missing there.
    private async Task InstallLoaderAsync(string java, CancellationToken token)
    {
        ProgressHeading.Text = "Installing NeoForge 21.1.265";
        ProgressSubtitle.Text = "NeoForge's installer runs in the background and downloads Minecraft 1.21.1. This takes a minute or two.";
        StandaloneSetup.RequireLauncherClosed();
        // The verified installer and its log stay next to the launcher settings, not in the game folder.
        var cache = Directory.CreateDirectory(Path.Combine(GameInstall.LocalAppData, "WarsAndZombiesSync")).FullName;
        var log = Path.Combine(cache, "neoforge-install.log");
        using var process = await OfficialNeoForgeInstaller.StartAsync(java, cache, StandaloneSetup.OfficialRoot, token);
        var output = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
        var errors = process.StandardError.ReadToEndAsync(CancellationToken.None);
        try { await process.WaitForExitAsync(token); }
        catch (OperationCanceledException)
        {
            try { process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
            throw;
        }
        await File.WriteAllTextAsync(log, await output + await errors, CancellationToken.None);
        if (!HasLoader)
            throw new InvalidDataException($"NeoForge 21.1.265 didn't install into {LoaderFolder} (installer exit code {process.ExitCode}). " +
                $"Its log: {log}. Close the Minecraft Launcher and press Play (or Install) again.");
    }

    /// <summary>Play: write the profile (with the chosen memory) and open the official Minecraft Launcher.</summary>
    private async Task OpenGameAsync()
    {
        if (fixture != null)
        {
            fixture.GameOpened?.Invoke(Memory);
            ShowStatus("Minecraft Launcher opened.", $"Select “{OfficialLauncherProfile.ProfileName}” and press Play.",
                $"Memory for Minecraft: {Memory} GB.", null, null, "Back", ShowHome);
            return;
        }
        string? java = null;
        if (!HasLoader && (java = await FindOrPickJavaAsync()) == null) return;
        await RunOperationAsync(Step.Play, "Opening the Minecraft Launcher", "Preparing the Wars & Zombies profile.", false, async token =>
        {
            if (java != null) await InstallLoaderAsync(java, token);
            if (session.Profile is { } profile) ManagedPolicy.EnsurePackFolders(profile);
            StandaloneSetup.RequireLauncherClosed();
            OfficialLauncherProfile.Register(StandaloneSetup.OfficialRoot, installRoot, Memory);
            StandaloneSetup.OpenOfficialLauncher();
            ShowStatus("Minecraft Launcher opened.", $"Select “{OfficialLauncherProfile.ProfileName}” and press Play.",
                $"Memory for Minecraft: {Memory} GB.", null, null, "Back", ShowHome);
        });
    }
}
