using WzSync.Core;
namespace WzSync.Core.Tests;
public sealed class PlannerTests : IDisposable
{
    private readonly string root=System.IO.Path.Combine(System.IO.Path.GetTempPath(),"wzsync-test-"+Guid.NewGuid().ToString("N"));
    public PlannerTests() => Directory.CreateDirectory(root);
    public void Dispose() => Directory.Delete(root,true);
    [Fact] public void Planning_add_manual_blocks_and_writes_nothing()
    {
        var plan=SyncPlanner.Create(new ProfilePaths(root),ManifestParser.Parse(ManifestTests.Json(ManifestTests.Row())));
        Assert.Equal(PlanAction.Add,Assert.Single(plan.Entries).Action); Assert.False(plan.CanApply); Assert.Empty(Directory.GetFileSystemEntries(root));
    }
    [Fact] public void Plan_contains_keep_update_remove_and_preserves_unmanaged()
    {
        Directory.CreateDirectory(System.IO.Path.Combine(root,"mods"));
        File.WriteAllText(System.IO.Path.Combine(root,"mods/a.jar"),"a");
        File.WriteAllText(System.IO.Path.Combine(root,"mods/old.jar"),"old");
        File.WriteAllText(System.IO.Path.Combine(root,"options.txt"),"personal");
        var snap=FileSnapshot.Capture(System.IO.Path.Combine(root,"mods/a.jar"));
        var json=ManifestTests.Json(ManifestTests.Row()).Replace(ManifestTests.Hash,snap.Sha256);
        var plan=SyncPlanner.Create(new ProfilePaths(root),ManifestParser.Parse(json));
        Assert.True(plan.CanApply); Assert.Contains(plan.Entries,e=>e.Action==PlanAction.Keep); Assert.Contains(plan.Entries,e=>e.Action==PlanAction.Remove);
        File.WriteAllText(System.IO.Path.Combine(root,"mods/a.jar"),"b");
        plan=SyncPlanner.Create(new ProfilePaths(root),ManifestParser.Parse(json)); Assert.Contains(plan.Entries,e=>e.Action==PlanAction.Update); Assert.False(plan.CanApply);
        Assert.Equal("personal",File.ReadAllText(System.IO.Path.Combine(root,"options.txt")));
    }
    private string Write(string relative,string text)
    {
        var full=System.IO.Path.Combine(root,relative); Directory.CreateDirectory(System.IO.Path.GetDirectoryName(full)!); File.WriteAllText(full,text); return full;
    }
    private static string Row(string path) =>
        $$"""{"path":"{{path}}","sha256":"{{ManifestTests.Hash}}","size":1,"source":"github","url":"https://github.com/Flinterino/wz-sync/releases/download/2026.11.18/{{ManifestTests.Hash}}.toml","page":null,"availability":"download","reason":null}""";
    [Fact] public void Owned_config_folder_updates_and_removes_but_leaves_caches_backups_and_programs()
    {
        Write("config/a.toml","old"); Write("config/sub/stale.json","x");
        Write("config/livinghorizon/impostors/m.png","cache"); Write("config/QuantifiedAPI/cache/c.json","cache");
        Write("config/b.toml.bak","backup"); Write("config/tool.exe","program");
        var plan=SyncPlanner.Create(new ProfilePaths(root),ManifestParser.Parse(ManifestTests.Json(Row("config/a.toml"),"\"config/\"")));
        Assert.Equal([("config/a.toml",PlanAction.Update),("config/sub/stale.json",PlanAction.Remove)],plan.Entries.Select(e=>(e.Path,e.Action)));
    }
    [Fact] public void A_players_options_txt_is_never_touched_and_default_options_update_like_configs()
    {
        // Releases no longer ship options.txt (owner, 30.11.2026), so it isn't even looked at.
        var current=ManifestTests.Json(Row("config/defaultoptions/keybindings.txt"),"\"config/\"");
        Write("options.txt","my keybinds"); Write("config/defaultoptions/keybindings.txt","mine");
        Assert.Equal([("config/defaultoptions/keybindings.txt",PlanAction.Update)],
            SyncPlanner.Create(new ProfilePaths(root),ManifestParser.Parse(current)).Entries.Select(e=>(e.Path,e.Action)));
        // An earlier release still listed it: the player's copy is kept all the same.
        var earlier=ManifestTests.Json(Row("options.txt")+","+Row("config/defaultoptions/keybindings.txt"),"\"options.txt\",\"config/\"");
        Assert.Equal([("config/defaultoptions/keybindings.txt",PlanAction.Update),("options.txt",PlanAction.Keep)],
            SyncPlanner.Create(new ProfilePaths(root),ManifestParser.Parse(earlier)).Entries.Select(e=>(e.Path,e.Action)));
        Assert.Equal("my keybinds",File.ReadAllText(System.IO.Path.Combine(root,"options.txt")));
    }
    [Fact] public void Listed_folders_never_touch_a_players_own_files()
    {
        Write("shaderpacks/MyOwnShader.zip","mine");
        var plan=SyncPlanner.Create(new ProfilePaths(root),ManifestParser.Parse(ManifestTests.Json(Row("shaderpacks/Pack.zip"),"\"shaderpacks/Pack.zip\"")));
        Assert.Equal(("shaderpacks/Pack.zip",PlanAction.Add),(Assert.Single(plan.Entries).Path,plan.Entries[0].Action));
    }
    [Fact] public void Narrowed_scope_never_removes_other_mods()
    {
        Directory.CreateDirectory(System.IO.Path.Combine(root,"mods")); File.WriteAllText(System.IO.Path.Combine(root,"mods/old.jar"),"old");
        var plan=SyncPlanner.Create(new ProfilePaths(root),ManifestParser.Parse(ManifestTests.Json("","\"mods/a.jar\""))); Assert.Empty(plan.Entries);
    }
    [Fact] public void Wrong_case_local_path_rejected()
    {
        Directory.CreateDirectory(System.IO.Path.Combine(root,"Mods"));
        Assert.Throws<InvalidDataException>(()=>SyncPlanner.Create(new ProfilePaths(root),ManifestParser.Parse(ManifestTests.Json())));
    }
    [Fact] public void Symlink_managed_parent_rejected()
    {
        var outside=System.IO.Path.Combine(root,"outside"); Directory.CreateDirectory(outside);
        try { Directory.CreateSymbolicLink(System.IO.Path.Combine(root,"mods"),outside); }
        catch(UnauthorizedAccessException) when(OperatingSystem.IsWindows()) { return; }
        Assert.Throws<InvalidDataException>(()=>new ProfilePaths(root).ResolveManaged("mods/a.jar"));
    }
    [Fact] public void Dangling_link_leaf_rejected()
    {
        Directory.CreateDirectory(System.IO.Path.Combine(root,"mods"));
        try { File.CreateSymbolicLink(System.IO.Path.Combine(root,"mods/a.jar"),System.IO.Path.Combine(root,"missing")); }
        catch(UnauthorizedAccessException) when(OperatingSystem.IsWindows()) { return; }
        Assert.Throws<InvalidDataException>(()=>new ProfilePaths(root).ResolveManaged("mods/a.jar"));
    }
    [Fact] public void Windows_junction_rejected()
    {
        if(!OperatingSystem.IsWindows()) return;
        Directory.CreateDirectory(System.IO.Path.Combine(root,"target"));
        using var process=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe",$"/c mklink /J \"{System.IO.Path.Combine(root,"mods")}\" \"{System.IO.Path.Combine(root,"target")}\"") { CreateNoWindow=true,UseShellExecute=false,RedirectStandardOutput=true });
        process!.WaitForExit(); Assert.Equal(0,process.ExitCode);
        try {
        Assert.Throws<InvalidDataException>(()=>new ProfilePaths(root).ResolveManaged("mods/a.jar"));
        } finally { Directory.Delete(System.IO.Path.Combine(root,"mods")); }
    }
}
