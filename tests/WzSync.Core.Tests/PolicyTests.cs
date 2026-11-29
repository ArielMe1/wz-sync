using WzSync.Core;

namespace WzSync.Core.Tests;

public sealed class PolicyTests
{
    [Theory]
    [InlineData("../mods/a.jar")]
    [InlineData("mods/../a.jar")]
    [InlineData("C:/mods/a.jar")]
    [InlineData("mods/a.jar:stream")]
    [InlineData("mods/CON.jar")]
    [InlineData("mods/a. ")]
    [InlineData("mods/sub/a.jar")]
    [InlineData("config/servers.dat")]
    [InlineData("config/defaultoptions/extra/servers.dat")]
    [InlineData("servers.dat")]
    [InlineData("config/usercache.json")]
    [InlineData("config/livinghorizon/impostors/a.png")]
    [InlineData("config/QuantifiedAPI/cache/a.json")]
    [InlineData("config/create.toml.bak")]
    [InlineData("kubejs/server_scripts/a.js.old")]
    [InlineData("options.txt.orig")]
    [InlineData("kubejs/run.exe")]
    [InlineData("config/x.dll")]
    [InlineData("resourcepacks/install.bat")]
    [InlineData("vista_ffmpeg_bin/other.exe")]
    [InlineData("saves/world/level.dat")]
    [InlineData("screenshots/a.png")]
    [InlineData("logs/latest.log")]
    [InlineData("Config/a.toml")]
    [InlineData(".wzsync/a")]
    [InlineData("mods\\a.jar")]
    [InlineData("Mods/a.jar")]
    public void Unsafe_or_unapproved_paths_are_rejected(string path) => Assert.Throws<InvalidDataException>(() => ManagedPolicy.ValidateFile(path));

    [Theory]
    [InlineData("mods/a.jar")]
    [InlineData("config/DistantHorizons.toml")]
    [InlineData("config/defaultoptions/options.txt")]
    [InlineData("config/defaultoptions/keybindings.txt")]
    [InlineData("config/defaultoptions/servers.dat")]   // the pack's default server list, fresh install only
    [InlineData("config/burnt/mappings/Burnt Block Mappings 1.21/.burnt_seed")]
    [InlineData("config/create-client.toml_backup1")]
    [InlineData("kubejs/startup_scripts/items.js")]
    [InlineData("kubejs/assets/wz/textures/item/card.png")]
    [InlineData("resourcepacks/wz_server_pack.zip")]
    [InlineData("shaderpacks/ComplementaryUnbound_r5.9.3.zip.txt")]
    [InlineData("datapacks/wz.zip")]
    [InlineData("options.txt")]
    [InlineData("vista_ffmpeg_sources.json")]
    [InlineData("diorama/config.json")]
    [InlineData("vista_ffmpeg_bin/ffmpeg.exe")]
    public void Approved_files_are_accepted(string path) => ManagedPolicy.ValidateFile(path);

    [Theory]
    [InlineData("mods/CON .jar")]
    [InlineData("mods/cOn   .jar")]
    [InlineData("mods/PRN .zip")]
    [InlineData("mods/nUl  .jar")]
    [InlineData("mods/COM1 .jar")]
    [InlineData("mods/lPt9  .zip")]
    [InlineData("mods/CONIN$")]
    [InlineData("mods/conout$")]
    [InlineData("mods/cOnIn$.jar")]
    [InlineData("mods/CONOUT$ .zip")]
    public void Windows_device_aliases_are_rejected(string path) => Assert.Throws<InvalidDataException>(() => ManagedPolicy.ValidateFile(path));
    [Theory]
    [InlineData("\"mods/\",\"config/\",\"kubejs/\"", true)]
    [InlineData("\"config/spice_of_life_berry/client.toml\"", true)]
    [InlineData("\"resourcepacks/wz_server_pack.zip\"", true)]
    [InlineData("\"resourcepacks/\"", false)]
    [InlineData("\"shaderpacks/\"", false)]
    [InlineData("\"config/spice_of_life_berry/\"", false)]
    [InlineData("\"saves/\"", false)]
    [InlineData("\"\"", false)]
    public void Only_owned_folders_can_be_scoped_whole(string managed, bool accepted)
    {
        var json = ManifestTests.Json("", managed);
        if (accepted) ManifestParser.Parse(json);
        else Assert.Throws<InvalidDataException>(() => ManifestParser.Parse(json));
    }

    [Fact]
    public void Policy_is_the_owners_export_set()
    {
        // Owner, 29.11.2026: releases match the CurseForge export ("I want these releases to match!").
        Assert.Equal(["mods/", "config/", "kubejs/", "resourcepacks/", "shaderpacks/", "datapacks/", ".analoglib/", "vista_ffmpeg_bin/",
            "options.txt", "vista_ffmpeg_sources.json", "diorama/config.json"], ManagedPolicy.Rules);
        Assert.Equal(["options.txt", "config/defaultoptions/"], ManagedPolicy.SeedOnly);
    }
}
