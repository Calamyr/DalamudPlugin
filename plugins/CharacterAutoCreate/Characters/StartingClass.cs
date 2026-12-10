namespace CharacterAutoCreate;

// ClassJob sheet row IDs used by the Global, China and Taiwan clients.
internal enum StartingClass : uint
{
    Gladiator = 1,
    Pugilist = 2,
    Marauder = 3,
    Lancer = 4,
    Archer = 5,
    Conjurer = 6,
    Thaumaturge = 7,
    Arcanist = 26,
}

internal static class StartingClasses
{
    private static readonly Dictionary<string, StartingClass> Names = PluginText.LocalizedNames<StartingClass>();

    public static bool TryParse(string name, out StartingClass value) => Names.TryGetValue(name, out value);
}
