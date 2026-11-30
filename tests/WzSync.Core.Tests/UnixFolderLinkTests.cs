using WzSync.Core;

namespace WzSync.Core.Tests;

/// <summary>macOS and Linux keep system folders behind links (/var on macOS, /home on Fedora Atomic and Bazzite).</summary>
public sealed class UnixFolderLinkTests
{
    [Fact]
    public void A_linked_folder_above_the_pack_is_followed_and_links_in_the_pack_are_still_refused()
    {
        if (OperatingSystem.IsWindows()) return;   // Windows still refuses every link on the way (and needs a privilege to make one)
        var root = Directory.CreateTempSubdirectory("wz-links-").FullName;
        try
        {
            var real = Directory.CreateDirectory(Path.Combine(root, "var", "home", "player", "WarsAndZombies")).FullName;
            Directory.CreateSymbolicLink(Path.Combine(root, "home"), "var/home");   // relative, like /home -> var/home
            // Absolute, with .. after a link: home/.. is var (where the link leads), so alias is var/home.
            Directory.CreateSymbolicLink(Path.Combine(root, "alias"), root + "/home/../home");
            var viaLink = Path.Combine(root, "home", "player", "WarsAndZombies");
            var realRoot = new ProfilePaths(real).Root;
            Assert.Equal(realRoot, new ProfilePaths(viaLink).Root);
            Assert.Equal(realRoot, new ProfilePaths(Path.Combine(root, "alias", "player", "WarsAndZombies")).Root);

            Directory.CreateSymbolicLink(Path.Combine(root, "pack"), real);   // the pack folder itself is a link
            Assert.Throws<InvalidDataException>(() => new ProfilePaths(Path.Combine(root, "pack")));
            Directory.CreateSymbolicLink(Path.Combine(real, "mods"), root);   // a folder inside the pack is a link
            Assert.Throws<InvalidDataException>(() => new ProfilePaths(viaLink).ResolveManaged("mods/a.jar"));
        }
        finally { Directory.Delete(root, true); }
    }
}
