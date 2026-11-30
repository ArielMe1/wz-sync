using System.Security.Cryptography;
using System.Text;
using WzSync.Core;
using WzSync.Release;

namespace WzSync.Core.Tests;

public sealed class ReleaseBundleTests : IDisposable
{
    private const string Tag = "2026.11.18";
    private static readonly byte[] OwnedBytes = Encoding.UTF8.GetBytes("fixture-owned-config");
    private static readonly string OwnedHash = Convert.ToHexStringLower(SHA256.HashData(OwnedBytes));
    private static readonly string OwnedName = OwnedHash + ".json";
    private readonly string root = Directory.CreateTempSubdirectory("wz-sync-release-fixture-").FullName;

    [Fact]
    public void Accepts_the_lite_manifest_with_one_owned_file_and_no_third_party_payload()
    {
        Fixture();
        Assert.Equal(1, ReleaseBundle.Validate(root, Tag));
        Assert.Equal(3, Directory.GetFileSystemEntries(root).Length);
    }

    [Theory]
    [InlineData("mods/wz_fixture.jar", true)]
    [InlineData("mods/external-fixture.jar", false)]
    public void Github_JAR_rows_follow_the_owned_path_contract(string path, bool accepted)
    {
        var name = OwnedHash + ".jar";
        var owned = $$"""{"path":"{{path}}","sha256":"{{OwnedHash}}","size":{{OwnedBytes.Length}},"source":"github","url":"https://github.com/Flinterino/wz-sync/releases/download/{{Tag}}/{{name}}","page":null,"availability":"download","reason":null}""";
        var full = ManifestTests.Json(owned);
        WriteManifest("lite", full.Replace("\"full\"", "\"lite\""));
        File.WriteAllBytes(Path.Combine(root, name), OwnedBytes);
        if (accepted) Assert.Equal(1, ReleaseBundle.Validate(root, Tag));
        else Assert.Throws<InvalidDataException>(() => ReleaseBundle.Validate(root, Tag));
    }

    [Theory]
    [InlineData("mods/opacnationsandwarfare-0.2.5-test.jar", "30633a2b43e56037fceb5ed8ee787277177dd916d9544da69655c6182e7207a5", true)]
    [InlineData("mods/seasonalfoliage-0.8.3.jar", "fd5d1f82b000959e4c1d641e17ad1eb566fb33b7c4c4f584b256bf7b6625a9dc", true)]
    [InlineData("mods/seasonalfoliage-0.9.1.jar", "6078287642b85c122fe247be784e0bf4e57f43178a936b01a0ebb3c1f6a3b39f", true)]
    [InlineData("mods/opacnationsandwarfare-0.2.5-test.jar", "wrong-hash", false)]
    [InlineData("mods/opacnationsandwarfare-0.2.6-test.jar", "30633a2b43e56037fceb5ed8ee787277177dd916d9544da69655c6182e7207a5", false)]
    [InlineData("mods/opacnationsandwarfare-0.2.7-test.jar", "c43299d3f3d35706f20bbe971fdc6915ceff8e6c5e10cbe2fa3b25f267ef4f34", true)]
    [InlineData("mods/seasonalfoliage-0.9.4.jar", "f25e79316d12055ee2ecf614fddde180c59a89c67dbea31ec8ef5cc70d6827e0", true)]
    [InlineData("mods/opacnationsandwarfare-0.2.7-test.jar", "f25e79316d12055ee2ecf614fddde180c59a89c67dbea31ec8ef5cc70d6827e0", false)]
    [InlineData("mods/seasonalfoliage-0.9.5.jar", "f25e79316d12055ee2ecf614fddde180c59a89c67dbea31ec8ef5cc70d6827e0", false)]
    [InlineData("mods/seasonalfoliage-0.9.4.jar", "F25E79316D12055EE2ECF614FDDDE180C59A89C67DBEA31EC8EF5CC70D6827E0", false)]
    [InlineData("mods/Analog-Audio-0.1.5-hotfix.1.jar", "effc623ad0b3e332bb29252f5c41f767cb194a47ce5ae195d186f442124807a3", true)]
    [InlineData("mods/create_kaboom-1.21.1-1.0.2-EA.jar", "342be2e2ee64aa3afe901829f72ba100ae4b70ee65499b0073631f7d02c9c42e", true)]
    [InlineData("mods/create_radar-5.0.4.1-1.21.1.jar", "492852c0e677c81560fce8a6e15bcad5dcfd9aa36bb267bdbddc7d4a6c665ea9", true)]
    [InlineData("mods/createinteroperable-0.1.410-experimental.jar", "1c22f2a79c6b1b62df606d1ac1854b3f6f3953380fd9e155eab42405971af4ee", true)]
    [InlineData("mods/hogtied-1.0.1.jar", "daff863319c2bd7b2efc602f5cd61c7d11bede92267753c5c65f97d569cc6b45", false)]
    [InlineData("mods/pointblank-world-impact-1.1.0.jar", "f484e45eb1652fc02e79059026a56c5f7f03b3a0a0c3dc65bccbb324607cc869", true)]
    [InlineData("mods/hogtied-1.0.2.jar", "daff863319c2bd7b2efc602f5cd61c7d11bede92267753c5c65f97d569cc6b45", false)]
    public void Non_Wz_project_jars_require_the_approved_path_and_hash(string path, string hash, bool allowed)
    {
        Assert.Equal(allowed, ReleaseBundle.IsApprovedProjectJar(path, hash));
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("extra")]
    [InlineData("size")]
    [InlineData("hash")]
    [InlineData("sidecar")]
    [InlineData("full")]
    [InlineData("version")]
    [InlineData("pack")]
    [InlineData("path")]
    [InlineData("url")]
    [InlineData("directory")]
    [InlineData("empty")]
    public void Rejects_unsafe_or_unmatched_bundle(string fault)
    {
        Fixture();
        switch (fault)
        {
            case "missing": File.Delete(Path.Combine(root, OwnedName)); break;
            case "extra": File.WriteAllText(Path.Combine(root, "unexpected.jar"), "fixture"); break;
            case "size": File.AppendAllText(Path.Combine(root, OwnedName), "more"); break;
            case "hash": File.WriteAllBytes(Path.Combine(root, OwnedName), new byte[OwnedBytes.Length]); break;
            case "sidecar": File.AppendAllText(Path.Combine(root, "manifest-lite.json.sha256"), "bad"); break;
            case "full": WriteManifest("full", File.ReadAllText(Path.Combine(root, "manifest-lite.json")).Replace("\"lite\"", "\"full\"")); break;
            case "version": ChangeLite(Tag, "v-wrong"); break;
            case "pack": ChangeLite("\"lite\"", "\"full\""); break;
            case "path": ChangeLite("config/sodium-options.json", "mods/../other.json"); break;
            case "url": ChangeLite("/Flinterino/wz-sync/", "/Other/project/"); break;
            case "directory": Directory.CreateDirectory(Path.Combine(root, "unexpected")); break;
            case "empty": WriteManifest("lite", ManifestTests.Json().Replace("\"full\"", "\"lite\"")); break;
        }
        Assert.Throws<InvalidDataException>(() => ReleaseBundle.Validate(root, Tag));
    }

    [Theory]
    [InlineData(true)]    // shipped as a file
    [InlineData(false)]   // only in the scope
    public void Releases_never_ship_or_manage_options_txt(bool shipped)
    {
        // Owner, 30.11.2026: players keep their own settings; new players get them from config/defaultoptions/.
        Fixture();
        ChangeLite("\"config/sodium-options.json\"]", "\"config/sodium-options.json\",\"options.txt\"]");
        if (shipped)
        {
            var name = OwnedHash + ".txt";
            var row = $$"""{"path":"options.txt","sha256":"{{OwnedHash}}","size":{{OwnedBytes.Length}},"source":"github","url":"https://github.com/Flinterino/wz-sync/releases/download/{{Tag}}/{{name}}","page":null,"availability":"download","reason":null}""";
            ChangeLite("\"files\":[", "\"files\":[" + row + ",");
            File.WriteAllBytes(Path.Combine(root, name), OwnedBytes);
        }
        var result = Assert.Throws<InvalidDataException>(() => ReleaseBundle.Validate(root, Tag));
        Assert.Contains("options.txt", result.Message);
    }

    [Fact]
    public void Rejects_linked_payload_when_symlinks_are_supported()
    {
        Fixture();
        var asset = Path.Combine(root, OwnedName);
        File.Delete(asset);
        try { File.CreateSymbolicLink(asset, Path.Combine(root, "unavailable")); }
        catch (UnauthorizedAccessException) when (OperatingSystem.IsWindows()) { return; }
        var result = Assert.Throws<InvalidDataException>(() => ReleaseBundle.Validate(root, Tag));
        Assert.Contains("regular files", result.Message);
    }

    [Fact]
    public void Empty_files_need_no_release_asset()
    {
        const string empty = "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855";
        var row = $$"""{"path":"config/catalogue_favourites.txt","sha256":"{{empty}}","size":0,"source":"github","url":"https://github.com/Flinterino/wz-sync/releases/download/{{Tag}}/{{empty}}.txt","page":null,"availability":"download","reason":null}""";
        var full = ManifestTests.Json(row, "\"config/\"");
        WriteManifest("lite", full.Replace("\"full\"", "\"lite\""));
        Assert.Equal(0, ReleaseBundle.Validate(root, Tag));
    }

    private void Fixture()
    {
        // Test-only bytes. Production manifests and owned payloads come from the upstream pack builder.
        var owned = $$"""{"path":"config/sodium-options.json","sha256":"{{OwnedHash}}","size":{{OwnedBytes.Length}},"source":"github","url":"https://github.com/Flinterino/wz-sync/releases/download/{{Tag}}/{{OwnedName}}","page":null,"availability":"download","reason":null}""";
        var external = $$"""{"path":"mods/fixture-cdn.jar","sha256":"{{ManifestTests.Hash}}","size":100,"source":"modrinth","url":"https://cdn.modrinth.com/example","page":null,"availability":"download","reason":null}""";
        var full = ManifestTests.Json(owned + "," + external, "\"mods/\",\"config/sodium-options.json\"");
        WriteManifest("lite", full.Replace("\"full\"", "\"lite\""));
        File.WriteAllBytes(Path.Combine(root, OwnedName), OwnedBytes);
    }

    private void ChangeLite(string before, string after) =>
        WriteManifest("lite", File.ReadAllText(Path.Combine(root, "manifest-lite.json")).Replace(before, after));

    private void WriteManifest(string pack, string json)
    {
        var name = $"manifest-{pack}.json";
        var bytes = Encoding.UTF8.GetBytes(json);
        File.WriteAllBytes(Path.Combine(root, name), bytes);
        File.WriteAllText(Path.Combine(root, name + ".sha256"),
            Convert.ToHexStringLower(SHA256.HashData(bytes)) + "  " + name + "\n");
    }

    public void Dispose() => Directory.Delete(root, true);
}
