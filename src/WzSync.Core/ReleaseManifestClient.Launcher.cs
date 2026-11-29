using System.Net;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace WzSync.Core;

/// <summary>
/// Where a launcher looks for its own updates. Two fixed channels only: the official one, and the owner's test channel
/// (TEST builds from the fork). Neither can be changed from a download. Pack manifests always come from the official repo.
/// </summary>
public sealed record LauncherChannel
{
    public static readonly LauncherChannel Official = new("/Flinterino/wz-sync/releases/", "WzSync.App.exe", "official");
    public static readonly LauncherChannel Test = new("/ArielMe1/wz-sync/releases/", "WzSync.App-TEST.exe", "test");

    private LauncherChannel(string releasePath, string assetName, string name) => (ReleasePath, AssetName, Name) = (releasePath, assetName, name);
    internal string ReleasePath { get; }
    public string AssetName { get; }
    public string Name { get; }
    public static LauncherChannel FromName(string? name) => name == Test.Name ? Test : Official;
}

/// <summary>A launcher build published in a tagged release, identified by its release checksum.</summary>
public sealed record LauncherRelease(string Tag, string Sha256)
{
    public LauncherChannel Channel { get; init; } = LauncherChannel.Official;
}

public sealed partial class ReleaseManifestClient
{
    public const string LauncherName = "WzSync.App.exe";
    public const long MaximumLauncherBytes = 512L * 1024 * 1024;

    /// <summary>
    /// Reads the launcher checksum from the channel's latest release through the same pinned route as the manifests.
    /// Returns null when the latest release already ships the running launcher.
    /// </summary>
    public async Task<LauncherRelease?> CheckLauncherAsync(string currentSha256, CancellationToken cancellationToken = default,
        LauncherChannel? channel = null)
    {
        channel ??= LauncherChannel.Official;
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(60));
        try
        {
            var (bytes, tag) = await ReadAssetAsync(channel.AssetName + ".sha256", null, MaximumChecksumBytes, deadline.Token,
                channel.ReleasePath).ConfigureAwait(false);
            var release = new LauncherRelease(tag, ParseLauncherChecksum(bytes, channel.AssetName)) { Channel = channel };
            return string.Equals(release.Sha256, currentSha256, StringComparison.OrdinalIgnoreCase) ? null : release;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new IOException("The launcher update check timed out.");
        }
        catch (HttpRequestException)
        {
            throw new IOException("Could not reach GitHub to check for launcher updates.");
        }
    }

    internal static string ParseLauncherChecksum(ReadOnlySpan<byte> bytes, string assetName = LauncherName)
    {
        if (bytes.Length > MaximumChecksumBytes || bytes.ContainsAnyExceptInRange((byte)0x0A, (byte)0x7E))
            throw new InvalidDataException("The launcher checksum is malformed.");
        var match = Regex.Match(System.Text.Encoding.ASCII.GetString(bytes),
            "^([0-9a-f]{64})  " + Regex.Escape(assetName) + @"(?:\r?\n)?\z", RegexOptions.CultureInvariant);
        if (!match.Success) throw new InvalidDataException("The launcher checksum is malformed.");
        return match.Groups[1].Value;
    }

    /// <summary>
    /// Downloads the launcher from the exact release tag into a new file at <paramref name="destination"/>
    /// and verifies its SHA-256 against the release checksum. A failed download leaves no file behind.
    /// </summary>
    public async Task DownloadLauncherAsync(LauncherRelease release, string destination, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(release);
        if (!IsReleaseTag(release.Tag) || !Regex.IsMatch(release.Sha256, "^[0-9a-f]{64}\\z"))
            throw new InvalidDataException("Invalid launcher release.");
        var channel = release.Channel;
        var uri = new Uri(Origin + channel.ReleasePath + $"download/{release.Tag}/" + channel.AssetName);
        var created = false;
        var complete = false;
        try
        {
            for (var redirects = 0; ; redirects++)
            {
                ValidateAsset(uri, channel.AssetName, release.Tag, channel.ReleasePath);
                using var response = await client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
                if (UrlPolicy.IsRedirect(response.StatusCode))
                {
                    uri = UrlPolicy.ResolveRedirect(uri, response.Headers.Location, redirects);
                    continue;
                }
                if (response.StatusCode != HttpStatusCode.OK)
                    throw new InvalidDataException("GitHub did not return the launcher for this release.");
                var expectedLength = response.Content.Headers.ContentLength;
                if (expectedLength > MaximumLauncherBytes) throw new InvalidDataException("The launcher exceeds its size limit.");

                var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, FileOptions.Asynchronous);
                created = true;
                await using (output)
                {
                    await using var input = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
                    using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                    var buffer = new byte[81920];
                    long total = 0;
                    while (true)
                    {
                        var count = await input.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
                        if (count == 0) break;
                        if (count > MaximumLauncherBytes - total) throw new InvalidDataException("The launcher exceeds its size limit.");
                        hash.AppendData(buffer, 0, count);
                        await output.WriteAsync(buffer.AsMemory(0, count), cancellationToken).ConfigureAwait(false);
                        total += count;
                    }
                    if (total == 0 || (expectedLength.HasValue && expectedLength != total))
                        throw new InvalidDataException("The launcher download is incomplete.");
                    if (Convert.ToHexStringLower(hash.GetHashAndReset()) != release.Sha256)
                        throw new InvalidDataException("The launcher SHA-256 does not match its release checksum.");
                    await output.FlushAsync(cancellationToken).ConfigureAwait(false);
                }
                // Re-read the closed file so the bytes on disk are the bytes that were verified.
                if (HashFile(destination) != release.Sha256)
                    throw new InvalidDataException("The staged launcher failed its SHA-256 check.");
                complete = true;
                return;
            }
        }
        catch (HttpRequestException)
        {
            throw new IOException("Could not download the launcher update.");
        }
        finally
        {
            if (created && !complete)
                try { File.Delete(destination); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    public static string HashFile(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920);
        return Convert.ToHexStringLower(SHA256.HashData(stream));
    }
}
