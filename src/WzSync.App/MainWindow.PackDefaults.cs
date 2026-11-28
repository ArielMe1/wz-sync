using System.Windows;
using WzSync.Core;

namespace WzSync.App;

public partial class MainWindow
{
    private async void PackDefaults_Click(object sender, RoutedEventArgs args)
    {
        var profile = session.Profile;
        if (profile == null || operation != null) return;
        await RunOperationAsync(Step.Review, "Checking pack settings", "Comparing the bundled settings with your install.",
            true, async token =>
            {
                var defaults = new PackDefaults();
                var plan = await Task.Run(() => SyncPlanner.Create(profile, defaults.Manifest(GameInstall.Pack)), token);
                token.ThrowIfCancellationRequested();
                SetStep(Step.Review, ReviewPane);
                var changed = plan.Entries.Count(row => row.Action != PlanAction.Keep);
                ReviewHeading.Text = "Review pack settings";
                ReviewSubtitle.Text = "Apply these mod settings and install the first-run options and keybind defaults.";
                ReviewSummary.Text = $"Wars & Zombies  ·  {ChangeCount(changed)}";
                ReviewGrid.ItemsSource = plan.Entries.Select(ReviewRow.FromPlan)
                    .Select(row => row with { Source = "Bundled pack settings" }).ToArray();
                ShowHashes.IsChecked = false;
                SetManualNotice("Your existing options.txt and keybinds stay in place. The defaults apply to a new install.");
                SetActions("Apply pack settings", changed > 0 ? () => ApplyDefaultsAsync(defaults, profile, plan) : null,
                    "Back", ShowHome, "Close Minecraft first. You can restore the previous files.");
            });
    }

    private Task ApplyDefaultsAsync(PackDefaults defaults, ProfilePaths profile, SyncPlan plan) =>
        RunOperationAsync(Step.Update, "Applying pack settings", "Checking the bundled files and backing up your install.",
            true, async token =>
            {
                using var gameCheck = System.Diagnostics.Process.GetProcessesByName("javaw").FirstOrDefault();
                if (gameCheck != null)
                    throw new System.IO.InvalidDataException("Close Minecraft before applying pack settings.");
                var progress = new Progress<SyncProgress>(report =>
                {
                    if (operation?.Token == token) ShowSyncProgress(report);
                });
                await Task.Run(() => defaults.ApplyAsync(profile, plan, token, progress), token);
                ShowStatus("Pack settings applied.", "Your install has the bundled mod configs and first-run defaults.",
                    "The previous files are available under Restore backup.", "Check for updates", CheckAsync,
                    "Back", ShowHome);
            });
}
