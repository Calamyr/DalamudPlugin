namespace CharacterAutoLogin;

internal static class LegacySettings
{
    public static void Import(string configDirectory, string configFile)
    {
        if (!Path.IsPathFullyQualified(configDirectory) || !Path.IsPathFullyQualified(configFile))
            return;

        var current = new DirectoryInfo(Path.TrimEndingDirectorySeparator(Path.GetFullPath(configDirectory)));
        var parent = current.Parent;
        if (parent is null || !current.Name.Equals("CharacterAutoLogin", StringComparison.OrdinalIgnoreCase))
            return;
        var timing = Path.Combine(parent.FullName, "CharacterAutoLogin.json");
        if (!Path.GetFullPath(configFile).Equals(timing, StringComparison.OrdinalIgnoreCase))
            return;

        CopyMissing(new FileInfo(Path.Combine(parent.FullName, "StellarAutoLogin.json")), timing);
        var legacy = new DirectoryInfo(Path.Combine(parent.FullName, "StellarAutoLogin"));
        var oldProfiles = new DirectoryInfo(Path.Combine(legacy.FullName, "profiles"));
        var newProfiles = new DirectoryInfo(Path.Combine(current.FullName, "profiles"));
        if (!oldProfiles.Exists || IsLink(legacy) || IsLink(oldProfiles) || IsLink(current) || IsLink(newProfiles))
            return;

        foreach (var source in oldProfiles.EnumerateFiles("*.json", SearchOption.TopDirectoryOnly))
        {
            var fingerprint = Path.GetFileNameWithoutExtension(source.Name);
            if (fingerprint.Length == 64 && fingerprint.All(Uri.IsHexDigit) &&
                source.Extension.Equals(".json", StringComparison.OrdinalIgnoreCase))
                CopyMissing(source, Path.Combine(newProfiles.FullName, source.Name));
        }
    }

    private static bool IsLink(FileSystemInfo entry) =>
        entry.Exists && (entry.Attributes & FileAttributes.ReparsePoint) != 0;

    private static void CopyMissing(FileInfo source, string destination)
    {
        if (!source.Exists || IsLink(source) || File.Exists(destination))
            return;

        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        var temporary = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var input = source.Open(FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
            using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                input.CopyTo(output);

            try
            {
                File.Move(temporary, destination, overwrite: false);
            }
            catch (IOException) when (File.Exists(destination))
            {
                // Another instance finished the import or saved its settings first.
            }
        }
        finally
        {
            File.Delete(temporary);
        }
    }
}
