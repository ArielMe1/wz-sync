namespace WzSync.Core;

/// <summary>
/// A player's own config changes survive pack updates (owner, 03.12.2026). The launcher records the SHA-256 of every
/// config/ file it installs. On the next update a config file that differs from that record was changed by the player (or
/// their game, such as the Create: Sky clouds switch or a minimap setting) and is kept as it is. Config files the player
/// never changed still get the pack's updates, and the pack can still add new ones.
/// </summary>
internal static class PlayerConfigs
{
    internal static bool Covers(string path) => path.StartsWith("config/",StringComparison.Ordinal);

    /// <summary>What the launcher last installed in config/, or null when it doesn't know (then updates work as before).
    /// Installs from before the record existed use the last update's journal, which lists every file it left in place.</summary>
    internal static Dictionary<string,string>? Installed(ProfilePaths profile)
    {
        var store=new JournalStore(profile);
        try
        {
            if(store.ReadInstalledConfigs() is { } record) return record;
            var index=store.Index();
            if(index.Last==null) return null;
            var journal=store.Load(index.Last);
            if(!journal.Scope.Contains("config/")) return null;
            return journal.Entries.Where(e=>Covers(e.Path) && e.Desired!=null)
                .ToDictionary(e=>e.Path,e=>e.Desired!.Sha256,StringComparer.Ordinal);
        }
        catch(Exception ex) when(ex is IOException or InvalidDataException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>A player's file the planner keeps: a config/ file that differs from what the launcher installed there, or
    /// one the launcher never installed and the pack doesn't ship.</summary>
    internal static bool IsPlayers(string path,FileSnapshot current,ManifestFile? desired,Dictionary<string,string>? installed) =>
        installed!=null && Covers(path) && (installed.TryGetValue(path,out var sha) ? sha!=current.Sha256 : desired==null);

    /// <summary>After an update: the pack's files are now installed; a player's kept file keeps its old record.</summary>
    internal static void RecordApply(JournalStore store,SyncPlan plan,Dictionary<string,string>? before)
    {
        var record=new Dictionary<string,string>(before ?? [],StringComparer.Ordinal);
        foreach(var entry in plan.Entries.Where(e=>Covers(e.Path)))
        {
            if(entry.Action is PlanAction.Add or PlanAction.Update) record[entry.Path]=entry.Desired!.Sha256;
            else if(entry.Action==PlanAction.Remove) record.Remove(entry.Path);
            else if(entry.Desired!=null && entry.Current!.Matches(entry.Desired)) record[entry.Path]=entry.Desired.Sha256;
        }
        Save(store,record);
    }

    /// <summary>After a restore: the files it put back are what the launcher installed there.</summary>
    internal static void RecordRestore(JournalStore store,RestorePlan plan,Dictionary<string,string>? before)
    {
        var record=new Dictionary<string,string>(before ?? [],StringComparer.Ordinal);
        foreach(var entry in plan.Entries.Where(e=>Covers(e.Path) && e.Action!=PlanAction.Keep))
            if(entry.Desired is { } restored) record[entry.Path]=restored.Sha256;
            else record.Remove(entry.Path);
        Save(store,record);
    }

    // Best effort: the update itself is done. Without a fresh record the next check falls back to the journal.
    private static void Save(JournalStore store,Dictionary<string,string> record)
    {
        try { store.WriteInstalledConfigs(record); }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) { }
    }
}
