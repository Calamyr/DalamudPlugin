using System.Text.Json;

namespace CharacterAutoLogin.Accounts;

internal sealed record Profile(AccountKey Key, string Label, uint DataCenter = 0, uint World = 0,
    bool AutoLogin = false)
{
    public const int FirstCharacterSlot = 1;
    public const int LastCharacterSlot = 8;

    public int CharacterSlot
    {
        get;
        init => field = Math.Clamp(value, FirstCharacterSlot, LastCharacterSlot);
    } = FirstCharacterSlot;
}

internal sealed class ProfileStore(string directory)
{
    private static readonly JsonSerializerOptions Format = new() { WriteIndented = true };

    public Profile? Read(AccountKey key)
    {
        if (!Enum.IsDefined(key.Launcher) || !Enum.IsDefined(key.Region) ||
            key is { Launcher: Launcher.Quick, Region: GameRegion.China } or { Launcher: Launcher.Soil, Region: GameRegion.Global } ||
            key.Fingerprint is not { Length: 64 } fingerprint || !fingerprint.All(Uri.IsHexDigit))
            return null;

        var path = Path.Combine(directory, fingerprint + ".json");
        try
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            var stored = JsonSerializer.Deserialize<Profile>(file);
            return stored?.Key == key ? stored : null;
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException or JsonException)
        {
            return null;
        }
    }

    public void Save(Profile profile)
    {
        Directory.CreateDirectory(directory);
        var target = Path.Combine(directory, profile.Key.Fingerprint + ".json");
        var temporary = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(profile, Format));
            File.Move(temporary, target, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }
}
