using System.Text.Json;
using CharacterAutoLogin.Accounts;

internal static class ProfileStoreChecks
{
    public static void Run()
    {
        var key = new AccountKey(Launcher.Quick, GameRegion.Global, new string('A', 64));
        var profile = new Profile(key, "Fixture") { DataCenter = 11, World = 406, AutoLogin = true };
        if (profile.CharacterSlot != 1)
            throw new InvalidOperationException("New profiles should default to character 1.");

        var directory = Directory.CreateTempSubdirectory("CharacterAutoLogin-test-");
        var file = Path.Combine(directory.FullName, key.Fingerprint + ".json");
        var store = new ProfileStore(directory.FullName);
        try
        {
            var legacy = JsonSerializer.SerializeToNode(profile)!.AsObject();
            legacy["CharacterSlot"] = 0;
            File.WriteAllText(file, legacy.ToJsonString());
            ExpectProfile(store, profile, "legacy slot 0");

            legacy.Remove("CharacterSlot");
            File.WriteAllText(file, legacy.ToJsonString());
            ExpectProfile(store, profile, "legacy missing slot");

            for (var slot = 1; slot <= 8; slot++)
            {
                var saved = profile with { CharacterSlot = slot };
                store.Save(saved);
                var loaded = store.Read(key);
                if (loaded?.CharacterSlot != slot || loaded != saved)
                    throw new InvalidOperationException($"Saving and reloading character {slot} changed the profile.");
            }
            CheckStellarAccounts(directory.FullName);
            CheckLauncherIsolation(directory.FullName);
        }
        finally
        {
            foreach (var fixture in directory.EnumerateFiles("*.json"))
                fixture.Delete();
            directory.Delete();
        }
        Console.WriteLine("Profile defaults, legacy character slots and slots 1 through 8 passed.");
    }

    private static void CheckStellarAccounts(string directory)
    {
        const string firstUid = "00000000-0000-4000-8000-000000000001";
        const string secondUid = "00000000-0000-4000-8000-000000000002";
        static AccountKey Key(string uid, GameRegion region) =>
            AccountKey.Create(Launcher.Stellar, region, LoginChannel.Standard, uid)
            ?? throw new InvalidOperationException("Invalid fixture UID.");

        var first = new Profile(Key(firstUid, GameRegion.Global), "Fixture", 11, 406, true);
        var second = new Profile(Key(secondUid, GameRegion.Global), "Fixture", 2, 40, false);
        var china = new Profile(Key(firstUid, GameRegion.China), "Fixture", 52, 1767, false);
        var store = new ProfileStore(directory);
        store.Save(first);
        store.Save(second);
        var legacy = JsonSerializer.SerializeToNode(china)!.AsObject();
        legacy.Remove("AutoLogin");
        File.WriteAllText(Path.Combine(directory, china.Key.Fingerprint + ".json"), legacy.ToJsonString());
        ExpectAccounts(first, second, china);

        first = first with { AutoLogin = false };
        second = second with { AutoLogin = true };
        store.Save(first);
        store.Save(second);
        ExpectAccounts(first, second, china);
        china = china with { AutoLogin = true };
        store.Save(china);
        ExpectAccounts(first, second, china);
        Console.WriteLine("Stellar Auto login preferences are isolated by UID and region.");

        void ExpectAccounts(params Profile[] expected)
        {
            var reopened = new ProfileStore(directory);
            foreach (var profile in expected)
                ExpectProfile(reopened, profile, "Stellar account preferences");
        }
    }

    private static void CheckLauncherIsolation(string directory)
    {
        const string name = "FixtureUser";
        var quickKey = AccountKey.Create(Launcher.Quick, GameRegion.Global, LoginChannel.Standard, name)!.Value;
        var superKey = AccountKey.Create(Launcher.Super, GameRegion.Global, LoginChannel.Standard, name)!.Value;
        var quick = new Profile(quickKey, name, 11, 406, true);
        var store = new ProfileStore(directory);
        store.Save(quick);

        if (store.Read(superKey) is not null)
            throw new InvalidOperationException("An unsaved account inherited another launcher's profile.");
        var fresh = new Profile(superKey, name);
        if (fresh.AutoLogin || fresh.World != 0 || fresh.DataCenter != 0 || fresh.CharacterSlot != 1)
            throw new InvalidOperationException("Unexpected defaults for a new account.");
        var super = fresh with { DataCenter = 2, World = 40, CharacterSlot = 8 };
        store.Save(super);
        ExpectProfile(store, super, "SuperLauncher account");
        ExpectProfile(store, quick, "same username in QuickLauncher");

        var superFile = Path.Combine(directory, superKey.Fingerprint + ".json");
        File.WriteAllText(superFile, "{");
        if (store.Read(superKey) is not null)
            throw new InvalidOperationException("A damaged account file should have no saved profile.");
        using (File.Open(superFile, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            ExpectProfile(store, quick, "unrelated inaccessible profile");
            try
            {
                store.Read(superKey);
                throw new InvalidOperationException("A storage access error was silently ignored.");
            }
            catch (IOException)
            {
                // A sharing violation on the requested file must reach the caller.
            }
        }

        var mismatches = new[] {
            superKey with { Launcher = Launcher.Quick },
            superKey with { Region = GameRegion.China },
            superKey with { Fingerprint = quickKey.Fingerprint },
        };
        foreach (var wrongKey in mismatches)
        {
            File.WriteAllText(superFile, JsonSerializer.Serialize(super with { Key = wrongKey }));
            if (store.Read(superKey) is not null)
                throw new InvalidOperationException("Loaded a profile with a mismatched account key.");
        }

        var invalidKeys = new[] {
            superKey with { Fingerprint = new string('X', 64) },
            superKey with { Launcher = Launcher.Soil, Region = GameRegion.Global },
        };
        foreach (var invalid in invalidKeys)
        {
            File.WriteAllText(Path.Combine(directory, invalid.Fingerprint + ".json"),
                JsonSerializer.Serialize(super with { Key = invalid }));
            if (store.Read(invalid) is not null)
                throw new InvalidOperationException("Loaded a profile with an invalid account key.");
        }
    }

    private static void ExpectProfile(ProfileStore store, Profile expected, string stage)
    {
        if (store.Read(expected.Key) != expected)
            throw new InvalidOperationException($"Unexpected profile after reading {stage}.");
    }
}
