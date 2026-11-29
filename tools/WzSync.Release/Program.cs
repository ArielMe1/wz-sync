using WzSync.Core;
using WzSync.Release;

// --repository ArielMe1/wz-sync checks a test release for the owner's fork (TEST launchers read their pack there).
var channel = args is [_, _, "--repository", var repository] ? repository switch
{
    "Flinterino/wz-sync" => LauncherChannel.Official,
    "ArielMe1/wz-sync" => LauncherChannel.Test,
    _ => null
} : args.Length == 2 ? LauncherChannel.Official : null;
if (channel == null || args is not [var directory, var tag, ..])
{
    Console.Error.WriteLine("Usage: WzSync.Release <bundle-directory> <release-tag> [--repository Flinterino/wz-sync|ArielMe1/wz-sync]");
    return 2;
}

try
{
    var count = ReleaseBundle.Validate(directory, tag, channel);
    Console.WriteLine($"Validated the Lite manifest/checksum pair and {count} owned assets.");
    return 0;
}
catch (InvalidDataException ex)
{
    Console.Error.WriteLine(ex.Message);
    return 1;
}
catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
{
    Console.Error.WriteLine("Could not read the release input.");
    return 1;
}
