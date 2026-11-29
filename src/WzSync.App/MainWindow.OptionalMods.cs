using System.IO;
using System.Windows;
using System.Windows.Controls;
using WzSync.Core;

namespace WzSync.App;

/// <summary>One row of the Optional mods card.</summary>
internal sealed record OptionalRow(OptionalMod Mod, OptionalState State)
{
    public string Label => Mod.Label;
    public string Disclaimer => Mod.Disclaimer;
    public bool IsOn => State == OptionalState.On;
    public bool CanToggle => State != OptionalState.NotInstalled;
    public string Note => State == OptionalState.NotInstalled ? "  ·  not in this pack" : State == OptionalState.Off ? "  ·  off" : "";
}

// Owner (29.11.2026): after installing, the player can turn extra mods off. Turned-off jar mods are parked in
// mods_disabled/ and left out of every update plan; config entries set one key. The list is data, not code.
public partial class MainWindow
{
    private readonly IReadOnlyList<OptionalMod> optionalMods = OptionalMods.Load();

    private IEnumerable<OptionalMod> OptionalOff =>
        optionalMods.Where(mod => (settings.OptionalOff ?? []).Contains(mod.Id));

    private void RefreshOptionalMods()
    {
        if (session.Profile is not { } install) { OptionalCard.Visibility = Visibility.Collapsed; return; }
        OptionalCard.Visibility = Visibility.Visible;
        OptionalList.ItemsSource = optionalMods.Select(mod =>
        {
            try { return new OptionalRow(mod, OptionalMods.State(install, mod)); }
            catch (Exception ex) when (IsExpected(ex)) { return new OptionalRow(mod, OptionalState.NotInstalled); }
        }).ToArray();
    }

    private void OptionalToggle_Click(object sender, RoutedEventArgs args)
    {
        if (sender is not CheckBox { Tag: OptionalRow row } box || session.Profile is not { } install) return;
        var on = box.IsChecked == true;
        if (operation != null)
        {
            RefreshOptionalMods();
            return;
        }
        try
        {
            OptionalMods.SetEnabled(install, row.Mod, on, checkGameClosed: fixture == null);
            var off = (settings.OptionalOff ?? []).Where(id => id != row.Mod.Id);
            settings = settings with { OptionalOff = (on ? off : off.Append(row.Mod.Id)).ToArray() };
            SaveSettings();
            FooterNote.Text = $"{row.Mod.Label} turned {(on ? "on" : "off")}." +
                (row.Mod.Kind == "remove-jar" && on ? " Press Play to check the files first." : "");
        }
        catch (Exception ex) when (IsExpected(ex))
        {
            Inform(ex is InvalidDataException ? ex.Message : $"{row.Mod.Label} could not be changed. Close Minecraft and try again.");
        }
        RefreshOptionalMods();
    }
}
