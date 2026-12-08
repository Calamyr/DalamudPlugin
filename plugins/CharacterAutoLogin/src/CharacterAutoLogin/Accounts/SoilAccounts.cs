using System.Text.Json;

namespace CharacterAutoLogin.Accounts;

internal static class SoilAccounts
{
    internal static LauncherAccount? ReadCurrent(string root)
    {
        using var config = LauncherJson.Read(Path.Combine(root, "launcherConfig.json"));
        if (config is null || config.RootElement.ValueKind != JsonValueKind.Object ||
            !config.RootElement.TryGetProperty("Account", out var account) || account.ValueKind != JsonValueKind.Object ||
            !account.TryGetProperty("CurrentAccountID", out var field) || field.ValueKind != JsonValueKind.String)
            return null;

        var id = field.GetString()!;
        var separator = id.LastIndexOf('|');
        if (separator <= 0)
            return null;

        var name = id[..separator];
        if (string.IsNullOrWhiteSpace(name))
            return null;

        var channel = id[(separator + 1)..] switch
        {
            "Sdo" => LoginChannel.Standard,
            "WeGame" => LoginChannel.WeGame,
            _ => (LoginChannel?)null,
        };
        if (!channel.HasValue)
            return null;

        var key = AccountKey.Create(Launcher.Soil, GameRegion.China, channel.Value, id)!.Value;
        return new LauncherAccount(key, channel == LoginChannel.WeGame ? $"{name} (WeGame)" : name);
    }
}
