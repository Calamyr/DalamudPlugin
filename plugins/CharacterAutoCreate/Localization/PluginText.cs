using System.Globalization;
using System.Text.Json;

namespace CharacterAutoCreate;

internal sealed class PluginText
{
    private static readonly Dictionary<string, Lazy<PluginText>> Catalogs =
        new[] { "en", "de", "fr", "it", "es", "ja", "ko", "no", "ru", "zh", "zh-Hant" }
            .ToDictionary(code => code, code => new Lazy<PluginText>(() => new PluginText(code)));
    private readonly Dictionary<string, string> strings;
    private readonly CultureInfo culture;

    private PluginText(string code)
    {
        culture = CultureInfo.GetCultureInfo(code == "zh" ? "zh-Hans" : code);
        using var stream = typeof(PluginText).Assembly.GetManifestResourceStream($"CharacterAutoCreate.Localization.{code}.json")
            ?? throw new InvalidOperationException($"Missing translation file for {code}.");
        strings = JsonSerializer.Deserialize<Dictionary<string, string>>(stream)!;
    }

    internal static PluginText English => Catalogs["en"].Value;

    internal static Dictionary<string, T> LocalizedNames<T>() where T : struct, Enum
    {
        var names = new Dictionary<string, T>(StringComparer.Ordinal);
        foreach (var value in Enum.GetValues<T>())
        {
            var key = value.ToString();
            foreach (var catalog in Catalogs.Values)
                names.TryAdd(catalog.Value[key], value);
        }
        return names;
    }

    internal static PluginText ForLanguage(string? language)
    {
        var code = language?.Trim().Replace('_', '-').ToLowerInvariant() ?? "";
        var parts = code.Split('-');
        var selected = parts[0] switch
        {
            "tw" => "zh-Hant", // Traditional Chinese in Dalamud's language menu.
            "zh" when parts.Contains("hans") => "zh",
            "zh" when parts.Contains("hant") || parts.Contains("tw") || parts.Contains("hk") || parts.Contains("mo") => "zh-Hant",
            "zh" => "zh",
            "nb" or "nn" or "no" => "no",
            _ => parts[0],
        };
        return Catalogs.TryGetValue(selected, out var catalog) ? catalog.Value : English;
    }

    internal string this[string key] => strings.TryGetValue(key, out var value) ? value : English.strings[key];
    internal string Format(string key, params object[] args) => string.Format(culture, this[key], args);
}

internal sealed class QueueMessageException(string key, params object[] args)
    : FormatException(PluginText.English.Format(key, args))
{
    internal string Translate(PluginText text) => text.Format(key, args);
}
