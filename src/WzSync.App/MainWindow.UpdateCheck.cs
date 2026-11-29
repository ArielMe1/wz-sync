using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using WzSync.Core;

namespace WzSync.App;

// Owner's note (round 3): check BOTH the launcher and the pack every time the launcher opens, offer a button to check
// again while it is open, and re-check on its own when it stays open for a long time.
public partial class MainWindow
{
    internal static readonly TimeSpan RecheckEvery = TimeSpan.FromMinutes(30);

    private readonly DispatcherTimer recheck = new() { Interval = RecheckEvery };
    private Task? checking;
    private SyncPlan? lastPlan;
    private SyncManifest? lastManifest;
    private Exception? packError;
    private int packChanges = -1;          // -1: not checked yet
    private DateTime? checkedAt;
    private bool checkedAutomatically;

    private bool NeedsAttention => launcherUpdate != null || packError != null || packChanges != 0;

    private void StartChecks()
    {
        recheck.Tick += async (_, _) =>
        {
            if (operation == null) await CheckEverythingAsync(automatic: true);
        };
        recheck.Start();
        _ = CheckEverythingAsync(automatic: false);
    }

    private void StopChecks() => recheck.Stop();

    private async void CheckNow_Click(object sender, RoutedEventArgs args)
    {
        if (operation != null) return;
        await CheckEverythingAsync(automatic: false);
    }

    /// <summary>Checks the launcher and the pack side by side, then refreshes the strip and an idle home screen.</summary>
    internal Task CheckEverythingAsync(bool automatic)
    {
        if (checking != null) return checking;
        checking = RunChecksAsync(automatic);
        return checking;
    }

    private async Task RunChecksAsync(bool automatic)
    {
        try
        {
            LauncherState.Text = "checking…";
            PackState.Text = "checking…";
            UpdateAvailability();
            await Task.WhenAll(CheckLauncherStateAsync(), CheckPackStateAsync());
            checkedAt = DateTime.Now;
            checkedAutomatically = automatic;
            // A manual check restarts the 30-minute clock.
            recheck.Stop();
            recheck.Start();
        }
        finally
        {
            checking = null;
            UpdateStrip();
            UpdateAvailability();
            // Refresh only an idle home screen; never pull the player out of a review, an error or a result.
            if (operation == null && new UIElement[] { CheckPane, PlayPane, InstallPane }.Any(pane => pane.Visibility == Visibility.Visible))
                ShowHome();
        }
    }

    private async Task CheckPackStateAsync()
    {
        packError = null;
        try
        {
            if (session.Profile is { } profile)
            {
                var plan = await session.CheckAvailabilityAsync(profile, GameInstall.Pack, CancellationToken.None);
                RecordPlan(plan);
            }
            else
            {
                lastManifest = await fetch(GameInstall.Pack, CancellationToken.None);
                packChanges = -1;
            }
        }
        catch (Exception ex) when (IsExpected(ex))
        {
            packError = ex;
        }
    }

    private void RecordPlan(SyncPlan plan)
    {
        lastPlan = plan;
        lastManifest = plan.Manifest;
        packError = null;
        packChanges = plan.Entries.Count(row => row.Action != PlanAction.Keep);
        UpdateStrip();
    }

    private void UpdateStrip()
    {
        (LauncherState.Text, LauncherDot.Fill) = launcherState switch
        {
            LauncherCheck.UpToDate => ("up to date" + ChannelTag, Brush("Good")),
            LauncherCheck.UpdateReady => ("update ready" + ChannelTag, Brush("Change")),
            LauncherCheck.Failed => ("couldn’t check", Brush("Bad")),
            LauncherCheck.Development => ("development build", Brush("Faint")),
            _ => ("checking…", Brush("Faint"))
        };
        (PackState.Text, PackDot.Fill) =
            packError != null ? ("couldn’t check", Brush("Bad")) :
            !Installed ? (lastManifest == null ? "checking…" : "not installed yet", Brush("Faint")) :
            packChanges < 0 ? ("checking…", Brush("Faint")) :
            packChanges == 0 ? ("up to date", Brush("Good")) :
            (ChangeCount(packChanges), Brush("Change"));
        CheckedText.Text = checkedAt is { } at
            ? $"{(checkedAutomatically ? "Checked again automatically" : "Checked")} {at:HH:mm}  ·  next check {at + RecheckEvery:HH:mm}"
            : "";
    }

    private Brush Brush(string key) => (Brush)FindResource(key);
    private static string ChannelTag => Channel == LauncherChannel.Test ? " (test)" : "";

    private void ShowCheck()
    {
        SetStep(Step.Check, CheckPane);
        CheckHeading.Text = checking != null ? "Checking for updates" :
            packError != null || launcherState == LauncherCheck.Failed ? "Couldn’t check every update" :
            NeedsAttention ? "Updates found" : "Everything is up to date";
        CheckSubtitle.Text = checkedAt is { } at
            ? $"Checked {(checkedAutomatically ? "automatically" : "")} at {at:HH:mm}. While the launcher stays open it checks again every {RecheckEvery.TotalMinutes:0} minutes."
                .Replace("Checked  at", "Checked at")
            : "Checking the launcher and the pack.";

        // launcher row
        LauncherCardButton.Visibility = launcherUpdate != null ? Visibility.Visible : Visibility.Collapsed;
        (LauncherTitle.Text, LauncherDetail.Text) = launcherState switch
        {
            LauncherCheck.UpdateReady => ($"New launcher in {launcherUpdate!.Tag}",
                "It downloads, checks its SHA-256 against the release, swaps itself and restarts."),
            LauncherCheck.Failed => ("Couldn’t check the launcher", "GitHub didn’t answer. Use Check now to try again."),
            LauncherCheck.Development => ("Development build", "Launcher self-update runs only in the released WzSync.App.exe."),
            LauncherCheck.UpToDate => ("Launcher is up to date", "This is the launcher from the latest release."),
            _ => ("Checking…", "")
        };

        // pack row
        if (packError != null)
        {
            PackTitle.Text = "Couldn’t check the pack";
            PackDetail.Text = packError is IOException or InvalidDataException ? packError.Message : "The release could not be read.";
            PackCardButton.Content = "Check again";
        }
        else if (packChanges > 0 && lastPlan != null)
        {
            var updates = lastPlan.Entries.Count(row => row.Action == PlanAction.Update);
            var adds = lastPlan.Entries.Count(row => row.Action == PlanAction.Add);
            var removals = lastPlan.Entries.Count(row => row.Action == PlanAction.Remove);
            PackTitle.Text = $"{ChangeCount(packChanges)}  ·  {FormatSize(DownloadBytes(lastPlan))}";
            PackDetail.Text = $"Release {lastPlan.Manifest.Version}  ·  " + string.Join(", ", new[]
            {
                adds > 0 ? $"{adds} new" : null, updates > 0 ? $"{updates} updated" : null, removals > 0 ? $"{removals} removed" : null
            }.Where(part => part != null));
            PackCardButton.Content = "Review changes";
        }
        else
        {
            PackTitle.Text = packChanges < 0 ? "Checking…" : "Pack is up to date";
            PackDetail.Text = lastPlan != null ? $"Release {lastPlan.Manifest.Version}" : "";
            PackCardButton.Content = "Continue to Play";
        }
        PackCardButton.Visibility = packChanges < 0 && packError == null ? Visibility.Collapsed : Visibility.Visible;
        CheckNote.Text = launcherUpdate != null && packChanges > 0
            ? "Do them in either order. Updating the launcher restarts it, and it checks again when it opens."
            : "";
        SetActions(null, null, null, null, "");
    }
}
