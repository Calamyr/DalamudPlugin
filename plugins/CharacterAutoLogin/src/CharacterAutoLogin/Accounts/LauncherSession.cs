using System.Reflection;
using System.Text.Json;

namespace CharacterAutoLogin.Accounts;

internal sealed record LauncherSession(Launcher Launcher, string Directory)
{
    internal static LauncherSession? Read(Assembly dalamudAssembly, GameRegion region)
    {
        // API 15 exposes the plugin's source repository, but keeps the game's startup
        // information on the internal host. Treat missing members as an unknown launcher.
        try
        {
            var hostType = dalamudAssembly.GetType("Dalamud.Dalamud");
            var service = dalamudAssembly.GetType("Dalamud.Service`1");
            if (hostType is null || service is null)
                return null;

            var get = service.MakeGenericType(hostType).GetMethod("Get",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static, Type.EmptyTypes);
            var host = get?.Invoke(null, null);
            if (host is null)
                return null;

            var startInfo = hostType.GetProperty("StartInfo",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(host);
            if (startInfo is null)
                return null;

            var type = startInfo.GetType();
            return Match(region, type.GetProperty("TroubleshootingPackData")?.GetValue(startInfo) as string,
                type.GetProperty("ConfigurationPath")?.GetValue(startInfo) as string,
                Environment.GetEnvironmentVariable("FFXIV_PORTABLE_EXECUTABLE"));
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or AmbiguousMatchException
            or TargetInvocationException or TargetException or MemberAccessException or TypeLoadException
            or IOException or NotSupportedException)
        {
            return null;
        }
    }

    internal static LauncherSession? Match(GameRegion region, string? pack, string? configurationPath,
        string? portableExecutable)
    {
        if (string.IsNullOrWhiteSpace(pack) || string.IsNullOrWhiteSpace(configurationPath))
            return null;

        try
        {
            if (!Path.IsPathFullyQualified(configurationPath) ||
                !string.Equals(Path.GetFileName(configurationPath), "dalamudConfig.json", StringComparison.OrdinalIgnoreCase))
                return null;

            var directory = Path.GetDirectoryName(Path.GetFullPath(configurationPath))!;
            // Dalamud has decoded --dalamud-tspack-b64 for this game instance.
            using var json = JsonDocument.Parse(pack);
            var data = json.RootElement;
            if (data.ValueKind != JsonValueKind.Object)
                return null;

            // Super 2.2.1 sends an empty object and places each region beside its portable executable.
            if (!data.EnumerateObject().Any())
            {
                var regionRoot = SuperAccounts.MatchDirectory(region, directory, portableExecutable);
                return regionRoot is null ? null : new LauncherSession(Launcher.Super, regionRoot);
            }

            if (!data.TryGetProperty("Official", out var official) || official.ValueKind != JsonValueKind.True ||
                !HasText(data, "LauncherVersion") || !HasText(data, "LauncherHash"))
                return null;

            if (data.TryGetProperty("IsAutoLogin", out _) || data.TryGetProperty("IsUidCache", out _))
                return region == GameRegion.Global && HasBoolean(data, "IsAutoLogin") && HasBoolean(data, "IsUidCache")
                    ? new LauncherSession(Launcher.Quick, directory) : null;

            if (region == GameRegion.China && HasBoolean(data, "DalamudEnabled") && HasBoolean(data, "BckMatch") &&
                data.TryGetProperty("DalamudLoadMethod", out var method) && method.ValueKind == JsonValueKind.Number &&
                data.TryGetProperty("ObservedGameVersion", out var version) && version.ValueKind == JsonValueKind.String)
                return new LauncherSession(Launcher.Soil, directory);

            return null;
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException or IOException or NotSupportedException)
        {
            return null;
        }
    }

    private static bool HasText(JsonElement data, string name) =>
        data.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String &&
        !string.IsNullOrWhiteSpace(value.GetString());

    private static bool HasBoolean(JsonElement data, string name) =>
        data.TryGetProperty(name, out var value) && value.ValueKind is JsonValueKind.True or JsonValueKind.False;
}
