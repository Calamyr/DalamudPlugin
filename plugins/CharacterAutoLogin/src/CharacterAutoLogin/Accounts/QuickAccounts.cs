using System.Text.Json;

namespace CharacterAutoLogin.Accounts;

internal static class QuickAccounts
{
    public static LauncherAccount? ReadCurrent(string directory)
    {
        using var config = LauncherJson.Read(Path.Combine(directory, "launcherConfigV3.json"));
        if (config is null || config.RootElement.ValueKind != JsonValueKind.Object ||
            !config.RootElement.TryGetProperty("CurrentAccountId", out var id) || id.ValueKind != JsonValueKind.String ||
            string.IsNullOrWhiteSpace(id.GetString()))
            return null;

        var currentId = id.GetString();
        using var list = LauncherJson.Read(Path.Combine(directory, "accountsList.json"));
        if (list is null || list.RootElement.ValueKind != JsonValueKind.Array)
            return null;

        foreach (var row in list.RootElement.EnumerateArray())
        {
            if (row.ValueKind != JsonValueKind.Object || !row.TryGetProperty("UserName", out var nameValue) ||
                nameValue.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(nameValue.GetString()))
                continue;

            var name = nameValue.GetString()!;
            var steam = ReadFlag(row, "UseSteamServiceAccount");
            var otp = ReadFlag(row, "UseOtp");
            if (!string.Equals(currentId, $"{name}-{otp}-{steam}", StringComparison.OrdinalIgnoreCase))
                continue;

            var channel = steam ? LoginChannel.Steam : LoginChannel.Standard;
            var key = AccountKey.Create(Launcher.Quick, GameRegion.Global, channel, name)!.Value;
            return new LauncherAccount(key, steam ? $"{name} (Steam)" : name);
        }

        return null;
    }

    private static bool ReadFlag(JsonElement row, string name) =>
        row.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;
}
