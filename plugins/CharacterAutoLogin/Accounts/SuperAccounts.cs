using System.Text.Json;

namespace CharacterAutoLogin.Accounts;

internal static class SuperAccounts
{
    internal static string? MatchDirectory(GameRegion region, string configDirectory, string? portableExecutable)
    {
        var regionName = region switch
        {
            GameRegion.Global => "ffxiv",
            GameRegion.China => "ffxiv_cn",
            _ => null,
        };
        if (regionName is null || string.IsNullOrWhiteSpace(configDirectory) || string.IsNullOrWhiteSpace(portableExecutable))
            return null;

        try
        {
            if (!Path.IsPathFullyQualified(configDirectory) || !Path.IsPathFullyQualified(portableExecutable) ||
                !string.Equals(Path.GetExtension(portableExecutable), ".exe", StringComparison.OrdinalIgnoreCase))
                return null;

            // The Windows portable launcher sets FFXIV_PORTABLE_EXECUTABLE even when the user renames it.
            var root = Path.GetDirectoryName(Path.GetFullPath(portableExecutable));
            if (root is null)
                return null;
            var regionRoot = Path.Combine(root, regionName);
            var actualConfig = Path.TrimEndingDirectorySeparator(Path.GetFullPath(configDirectory));
            return string.Equals(actualConfig, Path.Combine(regionRoot, "dalamud"), StringComparison.OrdinalIgnoreCase)
                ? regionRoot : null;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException)
        {
            return null;
        }
    }

    internal static LauncherAccount? ReadCurrent(string regionRoot, GameRegion region)
    {
        if (region is not (GameRegion.Global or GameRegion.China))
            return null;

        using var config = LauncherJson.Read(Path.Combine(regionRoot, "settings.json"));
        if (config is null || config.RootElement.ValueKind != JsonValueKind.Object)
            return null;
        var profile = config.RootElement;
        if (!profile.TryGetProperty("Account", out var current) || current.ValueKind != JsonValueKind.String ||
            !profile.TryGetProperty("Accounts", out var accounts) || accounts.ValueKind != JsonValueKind.Object)
            return null;

        var name = current.GetString();
        if (string.IsNullOrWhiteSpace(name) || !accounts.TryGetProperty(name, out var saved) || saved.ValueKind != JsonValueKind.Object)
            return null;

        // The launch request updates the active region's SteamAccount before authentication.
        var channel = LoginChannel.Standard;
        if (region == GameRegion.Global && profile.TryGetProperty("SteamAccount", out var steam))
        {
            if (steam.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                return null;
            if (steam.GetBoolean()) channel = LoginChannel.Steam;
        }

        var key = AccountKey.Create(Launcher.Super, region, channel, name)!.Value;
        return new LauncherAccount(key, channel == LoginChannel.Steam ? $"{name} (Steam)" : name);
    }
}
