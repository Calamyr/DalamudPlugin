using System.Globalization;

namespace CharacterAutoCreate;

// GuardianDeity sheet row IDs.
internal enum GuardianDeity
{
    Halone = 1, Menphina, Thaliak, Nymeia, Llymlaen, Oschon,
    Byregot, Rhalgr, Azeyma, Naldthal, Nophica, Althyk,
}

internal static class GuardianDeities
{
    private static readonly Dictionary<string, GuardianDeity> Names = PluginText.LocalizedNames<GuardianDeity>();

    static GuardianDeities()
    {
        foreach (var value in Enum.GetValues<GuardianDeity>())
            Names.Add(((int)value).ToString(CultureInfo.InvariantCulture), value);
    }

    public static bool TryParse(string name, out GuardianDeity value) => Names.TryGetValue(name, out value);
}
