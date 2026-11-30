using WzSync.Core;

namespace WzSync.App;

internal sealed record ReviewRow(string Action, string Path, string CurrentSize, string DesiredSize,
    string CurrentHash, string DesiredHash, string Source, string Provider, Uri? Page, string? Notes)
{
    public bool HasPage => PublicLinks.GetModPage(Provider, Page) != null;

    /// <summary>ADD green, UPDATE blue, REMOVE red; anything else muted (the WPF triggers did this before).</summary>
    public Avalonia.Media.IBrush? ActionBrush =>
        Avalonia.Application.Current is { } app && app.TryGetResource(Action switch { "ADD" => "Good", "UPDATE" => "Change", "REMOVE" => "Bad", _ => "Muted" }, null, out var brush)
            ? brush as Avalonia.Media.IBrush : null;

    internal static ReviewRow FromPlan(PlanEntry row)
    {
        var file = row.Desired;
        var provider = file?.Source ?? "";
        var page = PublicLinks.GetModPage(provider, file?.Page);
        var manual = file?.Availability == "manual";
        // Players see who serves the file; the exact host is still checked against the allow-list on every hop.
        var source = file == null ? "Your install" : provider switch
        {
            "curseforge" => "CurseForge", "modrinth" => "Modrinth", "github" => "GitHub", _ => "Manual"
        };
        if (manual && row.Action != PlanAction.Keep && page != null) source += " · manual";
        var reason = manual && row.Action != PlanAction.Keep ? FormatReason(file?.Reason) : null;
        return new(row.Action.ToString().ToUpperInvariant(), row.Path, Size(row.Current?.Size), Size(file?.Size),
            row.Current?.Sha256 ?? "—", file?.Sha256 ?? "—", source, provider, page, reason);
    }

    internal static ReviewRow FromRestore(RestoreEntry row) =>
        new(row.Action.ToString().ToUpperInvariant(), row.Path, Size(row.Current?.Size), Size(row.Desired?.Size),
            row.Current?.Sha256 ?? "—", row.Desired?.Sha256 ?? "—",
            row.Action is PlanAction.Add or PlanAction.Update ? "Local backup" : "Your install", "", null, null);

    // Readable sizes; the exact byte count is still enforced by the downloader.
    private static string Size(long? bytes) => bytes is long length ? MainWindow.FormatSize(length) : "—";

    private static string? FormatReason(string? reason) => reason == null
        ? null
        : new string(reason.Where(character => !char.IsControl(character)).Take(220).ToArray());
}
