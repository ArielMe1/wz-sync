using WzSync.Core;

namespace WzSync.Core.Tests;

public sealed class PinnedFilesTests : IDisposable
{
    private const string Ffmpeg = "3256173f3f8bffd7df12227c68adf68025edb1832273a9530688a7bb1ed8edec";
    private readonly string root = Directory.CreateTempSubdirectory("wzsync-pinned-").FullName;

    public void Dispose() => Directory.Delete(root, true);

    private static string Row(string path, string hash) =>
        $$"""{"path":"{{path}}","sha256":"{{hash}}","size":1,"source":"unresolved","url":null,"page":null,"availability":"manual","reason":"fixture"}""";

    [Fact]
    public void The_launcher_pins_the_four_tool_files()
    {
        Assert.Equal(new Dictionary<string, string>
        {
            ["vista_ffmpeg_bin/ffmpeg.exe"] = Ffmpeg,
            ["vista_ffmpeg_bin/ffprobe.exe"] = "f0d36ecbbdd3bcfac3efa078c96c7271c2e68b3810595552ac3b7f17e9a65c52",
            [".analoglib/bin/ffmpeg.exe"] = Ffmpeg,
            [".analoglib/bin/yt-dlp.exe"] = "f5389d3698ecde4ef06f4e6b1ce0294fe9ac1396228c8990b8d3416d6d177a7d",
        }, ManagedPolicy.PinnedFiles);
    }

    [Theory]
    [InlineData("vista_ffmpeg_bin/ffmpeg.exe")]
    [InlineData(".analoglib/bin/ffmpeg.exe")]
    public void A_pinned_path_parses_only_with_its_pinned_hash(string path)
    {
        var manifest = ManifestParser.Parse(ManifestTests.Json(Row(path, Ffmpeg), $"\"{path}\""));
        Assert.Equal(path, Assert.Single(manifest.Files).Path);
        Assert.Throws<InvalidDataException>(() => ManifestParser.Parse(ManifestTests.Json(Row(path, ManifestTests.Hash), $"\"{path}\"")));
    }

    [Theory]
    [InlineData("vista_ffmpeg_bin/other.exe")]
    [InlineData(".analoglib/bin/")]
    [InlineData("vista_ffmpeg_bin/")]
    public void Nothing_else_in_those_folders_is_allowed(string path)
    {
        Assert.Throws<InvalidDataException>(() => ManifestParser.Parse(ManifestTests.Json(Row(path, Ffmpeg), $"\"{path}\"")));
    }

    [Fact]
    public void Pack_folders_are_created_inside_the_profile_only()
    {
        var profile = new ProfilePaths(root);
        ManagedPolicy.EnsurePackFolders(profile);
        ManagedPolicy.EnsurePackFolders(profile);
        Assert.True(Directory.Exists(Path.Combine(root, "vista_web_content_cache")));
        Assert.True(Directory.Exists(Path.Combine(root, "datapacks")));
        Assert.Throws<InvalidDataException>(() => profile.ResolveManagedDirectory("saves"));
    }
}
