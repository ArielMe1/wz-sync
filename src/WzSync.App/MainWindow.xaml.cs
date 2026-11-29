using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Microsoft.Win32;
using WzSync.Core;

namespace WzSync.App;

/// <summary>Test seam: a temporary install folder, a fixed amount of RAM, and no settings written to this PC.</summary>
/// Tests never touch the real Minecraft Launcher: GameOpened records what Play would have done.
internal sealed record WindowFixture(string InstallRoot, int TotalRamGiB = 31, bool OfficialLauncher = true,
    bool LoaderReady = true, Action<int>? GameOpened = null);

/// <summary>Guided steps (approved in review round 3): Install, Check, Review, Update, Play.</summary>
public partial class MainWindow : Window
{
    private enum Step { Install, Check, Review, Update, Play }

    // TEST builds read the launcher and the pack from the owner's fork; official builds from Flinterino/wz-sync.
    private readonly ReleaseManifestClient releases = new(Channel);
    private readonly VerifiedDownloader downloader = new(Channel);
    private readonly SyncSession session;
    private readonly Func<PackChoice, CancellationToken, Task<SyncManifest>> fetch;
    private readonly WindowFixture? fixture;
    private readonly int totalRam;
    private LauncherSettings settings;
    private string installRoot;
    private Func<Task>? primaryAction;
    private Action? secondaryAction;
    private CancellationTokenSource? operation;
    private string? activeFile;
    private Step step;

    public MainWindow() : this(null, null) { }

    internal MainWindow(SyncSession? fixtureSession, WindowFixture? fixture)
    {
        this.fixture = fixture;
        fetch = releases.FetchAsync;
        session = fixtureSession ?? new SyncSession(fetch, downloader);
        if (fixtureSession != null) fetch = session.Fetch;
        settings = fixture == null ? GameInstall.ReadSettings() : new LauncherSettings(fixture.InstallRoot);
        installRoot = fixture?.InstallRoot ?? GameInstall.ResolvePath(settings);
        totalRam = fixture?.TotalRamGiB ?? MemoryPlan.ThisPcGiB;
        InitializeComponent();
        // Turned-off optional mods stay out of every update plan, so a check never puts them back.
        session.ManifestFilter = manifest => OptionalMods.Filter(manifest, OptionalOff);

        InstallSteps.ItemsSource = new[]
        {
            new { Number = "1", Text = "Install NeoForge 21.1.265" }, new { Number = "2", Text = "Download the mods and settings" },
            new { Number = "3", Text = "Check every file by SHA-256" }, new { Number = "4", Text = "Add the Minecraft Launcher profile" }
        };
        var memory = MemoryPlan.Clamp(settings.MemoryGiB ?? MemoryPlan.Recommended(totalRam), totalRam);
        foreach (var card in new[] { InstallMemory, PlayMemory })
        {
            card.Configure(totalRam, memory);
            card.Changed += MemoryChanged;
        }
        InstallProfileText.Text = $"Profile “{WzStandalone.OfficialLauncherProfile.ProfileName}” in the Minecraft Launcher";
        SelectInstall();
        ShowHome();
        Loaded += (_, _) => StartChecks();
    }

    private bool Installed => session.Profile != null;
    private int Memory => PlayMemory.Value;
    private bool HasLauncher => fixture?.OfficialLauncher ?? GameInstall.HasOfficialLauncher;
    private bool HasLoader => fixture?.LoaderReady ?? StandaloneSetup.HasLoader;

    private void SelectInstall()
    {
        session.Select(GameInstall.IsInstalled(installRoot) ? installRoot : null, GameInstall.Pack, standalone: true);
        FolderText.Text = installRoot;
        InstallFolderText.Text = installRoot;
    }

    private void SaveSettings()
    {
        if (fixture == null) GameInstall.SaveSettings(settings);
    }

    private void MemoryChanged(int value)
    {
        settings = settings with { MemoryGiB = value };
        InstallMemory.SetValue(value);
        PlayMemory.SetValue(value);
        SaveSettings();
    }

    // ---------------------------------------------------------------- the step screens
    private void ShowHome()
    {
        if (operation != null) return;
        session.DiscardReview();
        if (!Installed) ShowInstall();
        else if (NeedsAttention) ShowCheck();
        else ShowPlay(null);
    }

    private void ShowInstall()
    {
        SetStep(Step.Install, InstallPane);
        var full = lastManifest != null && GameInstall.CanInstallFrom(lastManifest);
        InstallStack.Text = $"Minecraft {WzStandalone.LiteInstance.MinecraftVersion}  ·  NeoForge 21.1.265" + (full
            ? $"  ·  {lastManifest!.Files.Count(file => file.Path.StartsWith("mods/", StringComparison.Ordinal))} mods  ·  {FormatSize(lastManifest.Files.Sum(file => file.Size))}"
            : "");
        NeedJavaEdition.Text = "•  Minecraft: Java Edition on your Microsoft account";
        NeedLauncher.Text = HasLauncher
            ? "✓  The official Minecraft Launcher (found)"
            : "✗  The official Minecraft Launcher: install it, open it once and sign in";
        NeedLauncher.Foreground = (Brush)FindResource(HasLauncher ? "Good" : "Bad");
        SetActions("Install", InstallAsync, null, null, "");
    }

    private void ShowPlay(string? summary)
    {
        SetStep(Step.Play, PlayPane);
        PlayVersion.Text = lastPlan == null ? "Matches the latest release." : $"On {lastPlan.Manifest.Version}, the latest release.";
        PlaySummary.Text = summary ?? "";
        PlaySummary.Visibility = string.IsNullOrEmpty(summary) ? Visibility.Collapsed : Visibility.Visible;
        RefreshOptionalMods();
        SetActions(null, null, null, null, "");
    }

    private Task CheckAsync()
    {
        return RunOperationAsync(Step.Check, "Checking for updates",
            "Reading the latest release and checking your install.", true, async token =>
            {
                var plan = await session.CheckAsync(token);
                RecordPlan(plan);
                ShowSyncReview(plan);
            });
    }

    private void ShowSyncReview(SyncPlan plan)
    {
        var changed = plan.Entries.Count(row => row.Action != PlanAction.Keep);
        var manual = plan.Entries.Count(row => (row.Action is PlanAction.Add or PlanAction.Update) &&
            row.Desired?.Availability == "manual");
        if (changed == 0)
        {
            ShowPlay(null);
            return;
        }
        SetStep(Step.Review, ReviewPane);
        ReviewHeading.Text = $"Review {ChangeCount(changed)}";
        ReviewSubtitle.Text = "Nothing changes until you approve. Old files go to a local backup you can restore.";
        ReviewSummary.Text = $"Wars & Zombies  ·  release {plan.Manifest.Version}  ·  {FormatSize(DownloadBytes(plan))} to download";
        ReviewGrid.ItemsSource = plan.Entries.Where(row => row.Action != PlanAction.Keep).Select(ReviewRow.FromPlan).ToArray();
        ShowHashes.IsChecked = false;
        SetManualNotice(manual > 0
            ? $"{manual} required {(manual == 1 ? "file needs" : "files need")} a manual download from the mod page. Download, place it in the mods folder, then check again."
            : null);
        if (manual > 0)
            SetActions("Check again", CheckAsync, "Back", ShowHome, "The update waits until every required file matches.");
        else
            SetActions("Approve & update", () => ApplyAsync(plan, changed), "Back", ShowHome, "");
    }

    private Task ApplyAsync(SyncPlan plan, int changed) => RunOperationAsync(Step.Update, "Updating",
        "Keep Minecraft closed. You can cancel until the files start to change.", true, async token =>
        {
            var progress = new Progress<SyncProgress>(report =>
            {
                if (operation?.Token == token) ShowSyncProgress(report);
            });
            await session.ApplyAsync(plan, token, progress);
            lastPlan = plan;
            packChanges = 0;
            UpdateStrip();
            ShowPlay($"{ChangeCount(changed)} applied  ·  the old files are in a local backup");
        });

    private void ShowSyncProgress(SyncProgress report)
    {
        var applying = report.Phase == SyncPhase.Applying;
        activeFile = report.Path;
        ProgressHeading.Text = applying ? "Backing up and applying" : "Downloading and checking files";
        ProgressSubtitle.Text = applying
            ? "Keep this window open until the approved changes finish. Cancel is off while files are changing."
            : "Your current files stay in place until every download has passed its SHA-256 and size check.";
        ProgressMeter.IsIndeterminate = false;
        ProgressMeter.Maximum = Math.Max(1, report.Total);
        ProgressMeter.Value = report.Completed;
        var file = report.Path == null ? "" : "  ·  " + report.Path;
        ProgressFile.Text = $"{report.Completed} of {report.Total} {(applying ? "changes applied" : "files checked")}{file}";
        if (applying) SetActions(null, null, null, null, "Cancel is off while files are changing.");
    }

    private async void PackCard_Click(object sender, RoutedEventArgs args)
    {
        if (operation != null) return;
        if (packError != null) await CheckEverythingAsync(automatic: false);
        else if (packChanges > 0) await CheckAsync();
        else ShowPlay(null);
    }

    private async void Play_Click(object sender, RoutedEventArgs args)
    {
        if (operation != null || !Installed) return;
        SyncPlan? plan = null;
        await RunOperationAsync(Step.Play, "Checking your install", "Making sure every file matches the release before playing.",
            true, async token =>
            {
                plan = await session.CheckAsync(token);
                RecordPlan(plan);
            });
        if (plan == null) return;
        if (plan.Entries.Any(row => row.Action != PlanAction.Keep)) ShowSyncReview(plan);
        else await OpenGameAsync();
    }

    // ---------------------------------------------------------------- restore and recovery (footer)
    private async void PrepareRestore_Click(object sender, RoutedEventArgs args) =>
        await RunOperationAsync(Step.Review, "Checking the last backup", "Preparing a list of every change the restore will make.",
            false, async _ => ShowRestoreReview(await session.PrepareRestoreAsync()));

    private void ShowRestoreReview(RestorePlan plan)
    {
        SetStep(Step.Review, ReviewPane);
        ReviewHeading.Text = "Restore your last backup";
        ReviewSubtitle.Text = "Review every change before restoring. Current versions are backed up first.";
        ReviewSummary.Text = $"Wars & Zombies  ·  {ChangeCount(plan.Entries.Count(row => row.Action != PlanAction.Keep))} to restore";
        ReviewGrid.ItemsSource = plan.Entries.Where(row => row.Action != PlanAction.Keep).Select(ReviewRow.FromRestore).ToArray();
        ShowHashes.IsChecked = false;
        SetManualNotice(null);
        SetActions("Restore backup", () => RestoreAsync(plan), "Back", ShowHome,
            "Check for updates again before playing.");
    }

    private Task RestoreAsync(RestorePlan plan) => RunOperationAsync(Step.Update, "Restoring the last backup",
        "Saving the current files and restoring the reviewed versions.", false, async token =>
        {
            await session.RestoreAsync(plan);
            ShowStatus("Backup restored.", "Check for updates before joining the server.",
                "Current versions were saved to a local backup.", "Check for updates", CheckAsync, "Back", ShowHome);
            _ = CheckEverythingAsync(automatic: false);
        });

    private async Task RecoverAsync()
    {
        if (MessageBox.Show(this, "Recover the previous files recorded by the interrupted update?",
                "Recover interrupted update", MessageBoxButton.YesNo, MessageBoxImage.Warning,
                MessageBoxResult.No) != MessageBoxResult.Yes) return;
        await RunOperationAsync(Step.Update, "Recovering the interrupted update", "Checking the journal and keeping local backups.",
            false, async _ =>
            {
                var recovered = await session.RecoverAsync();
                ShowStatus(recovered ? "Recovery complete." : "No interrupted update found.",
                    "Check for updates again before playing.", null, "Check for updates", CheckAsync, "Back", ShowHome);
            });
    }

    // ---------------------------------------------------------------- shared plumbing
    private async Task RunOperationAsync(Step shownStep, string title, string description, bool cancellable,
        Func<CancellationToken, Task> work)
    {
        if (operation != null) return;
        using var cancel = new CancellationTokenSource();
        operation = cancel;
        activeFile = null;
        SetStep(shownStep, ProgressPane);
        ProgressHeading.Text = title;
        ProgressSubtitle.Text = description;
        ProgressFile.Text = "";
        ProgressMeter.IsIndeterminate = true;
        SetActions(null, null, cancellable ? "Cancel" : null, cancellable ? RequestCancel : null, "");
        UpdateAvailability();
        try
        {
            await work(cancel.Token);
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            ShowStatus("Canceled.", "No files were changed.", null, "Check for updates", CheckAsync, "Back", ShowHome);
        }
        catch (RecoveryRequiredException)
        {
            ShowStatus("Recovery needed.", "An earlier update was interrupted. Review the log or recover before checking again.",
                null, "Recover interrupted update", RecoverAsync, "Back", ShowHome, isError: true);
        }
        catch (Exception ex) when (IsExpected(ex))
        {
            ShowError(ex, "Couldn’t finish this step.");
        }
        finally
        {
            operation = null;
            UpdateAvailability();
        }
    }

    private void RequestCancel()
    {
        operation?.Cancel();
        SecondaryButton.IsEnabled = false;
        FooterNote.Text = "Cancel requested. Waiting for the current step.";
    }

    private void ShowError(Exception ex, string title)
    {
        var reason = ex switch
        {
            InvalidDataException => ex.Message,
            InvalidOperationException => ex.Message,
            UnauthorizedAccessException => "Windows denied access to the install folder.",
            IOException when ex.Message is "Could not reach GitHub to check for updates." or "The release request timed out."
                => ex.Message,
            _ => "A file or network request could not be completed. Close Minecraft and check the log."
        };
        var detail = activeFile == null ? null : $"File: {activeFile}";
        ShowStatus(title, reason, detail, Installed ? "Check for updates" : null, Installed ? CheckAsync : null,
            "Back", ShowHome, isError: true);
    }

    private void ShowStatus(string heading, string subtitle, string? detail, string? primary, Func<Task>? action,
        string secondary, Action back, bool isError = false)
    {
        SetStep(step, StatusPane);
        StatusHeading.Text = heading;
        StatusHeading.Foreground = (Brush)FindResource(isError ? "Bad" : "Ink");
        StatusSubtitle.Text = subtitle;
        StatusDetails.Text = detail ?? "";
        StatusDetails.Visibility = detail == null ? Visibility.Collapsed : Visibility.Visible;
        SetActions(primary, action, secondary, back, "");
    }

    private void SetStep(Step current, UIElement pane)
    {
        step = current;
        foreach (var candidate in new UIElement[] { InstallPane, CheckPane, ReviewPane, ProgressPane, PlayPane, StatusPane })
            candidate.Visibility = candidate == pane ? Visibility.Visible : Visibility.Collapsed;
        BuildRail();
        UpdateAvailability();
    }

    /// <summary>The step rail: done steps are filled with a check, the current one is ringed.</summary>
    private void BuildRail()
    {
        RailHost.Children.Clear();
        string[] names = ["Install", "Check", "Review", "Update", "Play"];
        var current = (int)step;
        var lines = new Grid { Margin = new Thickness(30, 0, 30, 0) };
        var dots = new Grid { Margin = new Thickness(30, 0, 30, 0) };
        lines.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.5, GridUnitType.Star) });
        for (var i = 0; i < names.Length; i++)
        {
            if (i < names.Length - 1) lines.ColumnDefinitions.Add(new ColumnDefinition());
            dots.ColumnDefinitions.Add(new ColumnDefinition());
        }
        lines.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.5, GridUnitType.Star) });
        for (var i = 0; i < names.Length - 1; i++)
        {
            var line = new Rectangle { Height = 2, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(16, 20, 16, 0),
                Fill = (Brush)FindResource(i < current ? "Accent" : "Line") };
            Grid.SetColumn(line, i + 1);
            lines.Children.Add(line);
        }
        for (var i = 0; i < names.Length; i++)
        {
            var done = i < current;
            var circle = new Grid { Width = 26, Height = 26, Margin = new Thickness(0, 8, 0, 0) };
            circle.Children.Add(new Ellipse
            {
                Fill = (Brush)FindResource(done ? "Accent" : i == current ? "Soft" : "Paper"),
                Stroke = i == current ? (Brush)FindResource("Accent") : null, StrokeThickness = 2
            });
            if (done)
                circle.Children.Add(new System.Windows.Shapes.Path
                {
                    Data = Geometry.Parse("M 7,13.5 L 11,17.5 L 19,9"), Stroke = (Brush)FindResource("OnAccent"),
                    StrokeThickness = 2.4, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round
                });
            else
                circle.Children.Add(new TextBlock
                {
                    Text = (i + 1).ToString(), FontSize = 12, FontWeight = FontWeights.Bold,
                    Foreground = (Brush)FindResource(i == current ? "Ink" : "Muted"),
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
                });
            var label = new TextBlock
            {
                Text = names[i], FontSize = 12, Margin = new Thickness(0, 5, 0, 0), HorizontalAlignment = HorizontalAlignment.Center,
                FontWeight = i == current ? FontWeights.SemiBold : FontWeights.Normal,
                Foreground = (Brush)FindResource(i <= current ? "Ink" : "Muted")
            };
            var column = new StackPanel();
            column.Children.Add(circle);
            column.Children.Add(label);
            System.Windows.Automation.AutomationProperties.SetName(column,
                $"Step {i + 1} of 5: {names[i]}{(i == current ? ", current" : done ? ", done" : "")}");
            Grid.SetColumn(column, i);
            dots.Children.Add(column);
        }
        RailHost.Children.Add(lines);
        RailHost.Children.Add(dots);
    }

    private void SetActions(string? primary, Func<Task>? action, string? secondary, Action? back, string note)
    {
        primaryAction = action;
        secondaryAction = back;
        PrimaryButton.Content = primary;
        PrimaryButton.Visibility = primary == null ? Visibility.Collapsed : Visibility.Visible;
        PrimaryButton.IsEnabled = action != null;
        SecondaryButton.Content = secondary;
        SecondaryButton.Visibility = secondary == null ? Visibility.Collapsed : Visibility.Visible;
        SecondaryButton.IsEnabled = back != null;
        FooterNote.Text = note;
    }

    private void UpdateAvailability()
    {
        var idle = operation == null;
        var ready = idle && Installed;
        PackDefaultsButton.IsEnabled = ready;
        RestoreButton.IsEnabled = ready;
        ViewLogButton.IsEnabled = ready;
        CheckNowButton.IsEnabled = idle && checking == null;
        ChangeFolderButton.IsEnabled = idle;
        PlayButton.IsEnabled = idle;
        LauncherCardButton.IsEnabled = idle;
        PackCardButton.IsEnabled = idle;
    }

    private void SetManualNotice(string? text)
    {
        ManualNotice.Text = text ?? "";
        ManualNotice.Visibility = text == null ? Visibility.Collapsed : Visibility.Visible;
    }

    private void HashVisibility_Changed(object sender, RoutedEventArgs args)
    {
        if (OldHashColumn is null || NewHashColumn is null) return;
        var visibility = ShowHashes.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        OldHashColumn.Visibility = visibility;
        NewHashColumn.Visibility = visibility;
    }

    private async void Primary_Click(object sender, RoutedEventArgs args)
    {
        if (operation == null && primaryAction != null) await primaryAction();
    }

    private void Secondary_Click(object sender, RoutedEventArgs args) => secondaryAction?.Invoke();

    private void OpenSource_Click(object sender, RoutedEventArgs args) =>
        OpenExternal("https://github.com/Flinterino/wz-sync");

    private void OpenModPage_Click(object sender, RoutedEventArgs args)
    {
        if (sender is Button { DataContext: ReviewRow row } &&
            PublicLinks.GetModPage(row.Provider, row.Page) is Uri page)
            OpenExternal(page.AbsoluteUri);
    }

    private void OpenInstallFolder_Click(object sender, RoutedEventArgs args)
    {
        if (Directory.Exists(installRoot)) OpenExternal(installRoot);
    }

    private void ViewLog_Click(object sender, RoutedEventArgs args)
    {
        try
        {
            var profile = session.Profile;
            var folder = profile?.GetExistingLogDirectory();
            var name = folder == null ? null : Directory.EnumerateFiles(folder, "sync-*.log")
                .Select(System.IO.Path.GetFileName).OrderDescending(StringComparer.Ordinal).FirstOrDefault();
            if (profile == null || folder == null || name == null)
            {
                Inform("There is no update log yet.");
                return;
            }
            using var reader = new StreamReader(profile.OpenSyncLog(name));
            var buffer = new char[256 * 1024];
            var length = reader.ReadBlock(buffer, 0, buffer.Length);
            var content = new string(buffer, 0, length);
            if (reader.Peek() >= 0) content += "\n\nOpen the log folder to read the rest of this log.";
            var openFolder = new Button { Content = "Open log folder", Margin = new Thickness(14, 0, 14, 14), HorizontalAlignment = HorizontalAlignment.Left };
            openFolder.Click += (_, _) => OpenExternal(folder);
            var layout = new DockPanel();
            DockPanel.SetDock(openFolder, Dock.Bottom);
            layout.Children.Add(openFolder);
            layout.Children.Add(new TextBox
            {
                Text = content, Margin = new Thickness(14), Padding = new Thickness(10),
                Background = (Brush)FindResource("Surface"), Foreground = (Brush)FindResource("Ink"),
                FontFamily = new FontFamily("Consolas"), IsReadOnly = true, TextWrapping = TextWrapping.Wrap,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto
            });
            var window = new Window
            {
                Title = "Latest update log", Owner = this, WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Width = 790, Height = 500, Background = (Brush)FindResource("Paper"), Content = layout
            };
            window.Resources.MergedDictionaries.Add(Resources.MergedDictionaries[0]);
            window.ShowDialog();
        }
        catch (Exception ex) when (IsExpected(ex))
        {
            Inform("The update log could not be read.");
        }
    }

    private void OpenExternal(string destination)
    {
        try { using var process = Process.Start(new ProcessStartInfo(destination) { UseShellExecute = true }); }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            Inform("Windows could not open the requested location.");
        }
    }

    private void Inform(string message) =>
        MessageBox.Show(this, message, "Wars & Zombies Sync", MessageBoxButton.OK, MessageBoxImage.Information);

    private static string ChangeCount(int count) => $"{count} {(count == 1 ? "change" : "changes")}";

    private static long DownloadBytes(SyncPlan plan) =>
        plan.Entries.Where(row => row.Action is PlanAction.Add or PlanAction.Update).Sum(row => row.Desired?.Size ?? 0);

    internal static string FormatSize(long bytes) => bytes switch
    {
        >= 1024L * 1024 * 1024 => $"{bytes / (1024.0 * 1024 * 1024):0.0} GB",
        >= 1024L * 1024 => $"{bytes / (1024.0 * 1024):0.0} MB",
        >= 1024 => $"{bytes / 1024.0:0.0} KB",
        _ => $"{bytes} B"
    };

    private static bool IsExpected(Exception ex) =>
        ex is InvalidDataException or InvalidOperationException or IOException or UnauthorizedAccessException or ArgumentException;

    protected override void OnClosing(CancelEventArgs e)
    {
        if (operation != null)
        {
            e.Cancel = true;
            FooterNote.Text = "Wait for the current step to finish.";
        }
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        StopChecks();
        downloader.Dispose();
        releases.Dispose();
        base.OnClosed(e);
    }
}
