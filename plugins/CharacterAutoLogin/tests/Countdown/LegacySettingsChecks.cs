using System.Text;
using CharacterAutoLogin;

internal static class LegacySettingsChecks
{
    public static void Run()
    {
        var root = Directory.CreateTempSubdirectory("CharacterAutoLogin-migration-");
        try
        {
            var oldTiming = Path.Combine(root.FullName, "StellarAutoLogin.json");
            var newTiming = Path.Combine(root.FullName, "CharacterAutoLogin.json");
            var oldProfiles = root.CreateSubdirectory(Path.Combine("StellarAutoLogin", "profiles"));
            var current = root.CreateSubdirectory("CharacterAutoLogin");
            var newProfiles = current.CreateSubdirectory("profiles");
            var imported = new string('A', 64) + ".json";
            var existing = new string('b', 64) + ".json";
            var timing = Encoding.UTF8.GetBytes("\uFEFF{ \"ActionDelaySeconds\" : 7 }\r\n");
            var profile = Encoding.UTF8.GetBytes("{ \"AutoLogin\": true }\r\n");
            var own = Encoding.UTF8.GetBytes("{}");
            File.WriteAllBytes(oldTiming, timing);
            File.WriteAllBytes(Path.Combine(oldProfiles.FullName, imported), profile);
            File.WriteAllBytes(Path.Combine(oldProfiles.FullName, existing), profile);
            File.WriteAllBytes(Path.Combine(newProfiles.FullName, existing), own);
            File.WriteAllText(Path.Combine(oldProfiles.FullName, "notes.json"), "{}");
            File.WriteAllText(Path.Combine(oldProfiles.FullName, new string('X', 64) + ".json"), "{}");
            File.WriteAllText(Path.Combine(oldProfiles.FullName, new string('1', 64) + ".bak"), "{}");

            LegacySettings.Import(Path.Combine(root.FullName, "UnrelatedPlugin"), newTiming);
            LegacySettings.Import(current.FullName, Path.Combine(root.FullName, "UnrelatedPlugin.json"));
            if (File.Exists(newTiming) || newProfiles.GetFiles().Length != 1)
                throw new InvalidOperationException("Imported into an unexpected configuration location.");

            Parallel.For(0, 4, _ => LegacySettings.Import(current.FullName, newTiming));
            ExpectBytes(newTiming, timing);
            ExpectBytes(Path.Combine(newProfiles.FullName, imported), profile);
            ExpectBytes(Path.Combine(newProfiles.FullName, existing), own);
            if (newProfiles.GetFiles().Length != 2 || root.GetFiles("*.tmp").Length != 0)
                throw new InvalidOperationException("Unexpected files after migrating account profiles.");

            File.WriteAllBytes(newTiming, own);
            File.WriteAllBytes(Path.Combine(newProfiles.FullName, imported), own);
            var later = new string('c', 64) + ".json";
            File.WriteAllBytes(Path.Combine(oldProfiles.FullName, later), profile);
            LegacySettings.Import(current.FullName, newTiming);
            ExpectBytes(newTiming, own);
            ExpectBytes(Path.Combine(newProfiles.FullName, imported), own);
            ExpectBytes(Path.Combine(newProfiles.FullName, later), profile);
            ExpectBytes(oldTiming, timing);
            ExpectBytes(Path.Combine(oldProfiles.FullName, imported), profile);
            ExpectBytes(Path.Combine(oldProfiles.FullName, existing), profile);
        }
        finally
        {
            root.Delete(recursive: true);
        }
        Console.WriteLine("Legacy settings import, concurrent starts and existing settings passed.");
    }

    private static void ExpectBytes(string path, byte[] expected)
    {
        if (!File.ReadAllBytes(path).AsSpan().SequenceEqual(expected))
            throw new InvalidOperationException($"Unexpected bytes in {Path.GetFileName(path)}.");
    }
}
