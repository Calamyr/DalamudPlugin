using System.Text.Json;
using System.Text.Json.Nodes;
using CharacterAutoLogin.Accounts;

internal static class LauncherAccountChecks
{
    private const string QuickPack = """
        {"When":"2026-01-12T08:00:00Z","Official":true,"LauncherVersion":"7.0.20","LauncherHash":"a1b2c3d",
         "IsUidCache":true,"IsAutoLogin":false,"SteamIntegration":false,"Platform":0}
        """;
    private const string SoilPack = """
        {"When":"2026-01-12T08:00:00Z","Official":true,"LauncherVersion":"1.0","LauncherHash":"a1b2c3d",
         "DalamudEnabled":true,"DalamudLoadMethod":0,"DpiAwareness":0,"ObservedGameVersion":"2026.01.01.0000.0000",
         "BckMatch":true}
        """;

    public static void Run()
    {
        const string uid = "00000000-0000-4000-8000-000000000001";
        static LauncherSession? UnexpectedLookup() => throw new InvalidOperationException("Unexpected launcher lookup.");
        foreach (var region in new[] { GameRegion.Global, GameRegion.China })
        {
            var stellar = LauncherAccount.Resolve(region, uid, UnexpectedLookup);
            var expectedKey = AccountKey.Create(Launcher.Stellar, region, LoginChannel.Standard, uid);
            Check(stellar is not null && stellar.Key == expectedKey, "Stellar UID takes precedence");
        }
        Check(LauncherAccount.Resolve(GameRegion.China, null, () => null) is null, "unknown Chinese session");
        Check(LauncherAccount.Resolve(GameRegion.Global, "invalid-uid", UnexpectedLookup) is null, "invalid Stellar UID");

        var directory = Directory.CreateTempSubdirectory("CharacterAutoLogin-launcher-test-");
        try
        {
            var config = Path.Combine(directory.FullName, "dalamudConfig.json");
            CheckSessionPack(config, directory.FullName);
            CheckQuickAccounts(config, directory);
            var profiles = new ProfileStore(Path.Combine(directory.FullName, "profiles"));
            CheckSoil(directory.CreateSubdirectory("soil-custom"), profiles);
            CheckSuper(directory.CreateSubdirectory("super-portable"), profiles);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
        Console.WriteLine("Stellar, QuickLauncher, Soil and SuperLauncher session and account checks passed.");
    }

    private static void CheckSessionPack(string config, string directory)
    {
        LauncherSession? Quick(string? pack, string? path) => LauncherSession.Match(GameRegion.Global, pack, path, null);
        Check(Quick(QuickPack, config) == new LauncherSession(Launcher.Quick, directory), "official Quick custom directory");
        foreach (var pack in new[] { null, "", "{", "{}", SoilPack })
            Check(Quick(pack, config) is null, "unknown launcher pack");
        foreach (var field in new[] { "Official", "LauncherVersion", "LauncherHash", "IsUidCache", "IsAutoLogin" })
        {
            var partial = JsonNode.Parse(QuickPack)!.AsObject();
            partial.Remove(field);
            Check(Quick(partial.ToJsonString(), config) is null, $"pack without {field}");
        }
        var unofficial = JsonNode.Parse(QuickPack)!.AsObject();
        unofficial["Official"] = false;
        Check(Quick(unofficial.ToJsonString(), config) is null, "unofficial build");
        foreach (var path in new[] { null, "", "dalamudConfig.json", Path.Combine(directory, "other.json") })
            Check(Quick(QuickPack, path) is null, "invalid configuration path");
        Check(LauncherSession.Match(GameRegion.China, QuickPack, config, null) is null, "Quick pack on a Chinese client");
        var incomplete = JsonNode.Parse(SoilPack)!.AsObject();
        incomplete.Remove("BckMatch");
        Check(LauncherSession.Match(GameRegion.China, incomplete.ToJsonString(), config, null) is null,
            "incomplete Soil diagnostics");
    }

    private static void CheckQuickAccounts(string config, DirectoryInfo directory)
    {
        const string name = "Fixture-User-01";
        const string other = "Other-User";
        var list = Path.Combine(directory.FullName, "accountsList.json");
        var settings = Path.Combine(directory.FullName, "launcherConfigV3.json");
        var profiles = new ProfileStore(directory.CreateSubdirectory("profiles").FullName);
        void Current(string id) => File.WriteAllText(settings, JsonSerializer.Serialize(new { CurrentAccountId = id }));
        LauncherAccount? Resolve(string? pack = QuickPack) => ResolveSession(GameRegion.Global, pack, config);
        static object Row(string user, bool otp = false, bool steam = false) =>
            new { UserName = user, UseOtp = otp, UseSteamServiceAccount = steam };

        File.WriteAllText(list, JsonSerializer.Serialize(new[] { Row(name), Row(other), Row(name, true), Row(name, true, true) }));
        Current($"{name}-False-False");
        var standard = Resolve();
        var standardKey = AccountKey.Create(Launcher.Quick, GameRegion.Global, LoginChannel.Standard, name)!.Value;
        Check(standard is not null && standard.Key == standardKey && standard.Label == name, "hyphenated standard account");
        var saved = new Profile(standardKey, name, 11, 406, true);
        profiles.Save(saved);
        Current($"{other}-False-False");
        var switched = Resolve();
        Check(switched is not null && switched.Key == AccountKey.Create(Launcher.Quick, GameRegion.Global,
            LoginChannel.Standard, other) && profiles.Read(switched.Key) is null, "switch to second saved account");
        Current($"{name}-True-False");
        var otp = Resolve();
        Check(otp is not null && otp.Key == standardKey && profiles.Read(otp.Key) == saved, "OTP preserves saved preferences");
        Current($"{name}-True-True");
        var steam = Resolve();
        var steamKey = AccountKey.Create(Launcher.Quick, GameRegion.Global, LoginChannel.Steam, name);
        Check(steam is not null && steam.Key == steamKey && steam.Key != standardKey &&
            profiles.Read(steam.Key) is null, "Steam account remains separate");
        Check(Resolve(SoilPack) is null && Resolve(null) is null, "foreign sessions cannot claim a saved Quick account");
        var superKey = AccountKey.Create(Launcher.Super, GameRegion.Global, LoginChannel.Standard, name)!.Value;
        Check(profiles.Read(superKey) is null, "same username from another launcher");

        File.WriteAllText(list, JsonSerializer.Serialize(new[] { Row(name) }));
        File.Delete(settings);
        Check(Resolve() is null, "single saved account without settings");
        File.WriteAllText(settings, "{}");
        Check(Resolve() is null, "single saved account without CurrentAccountId");
        Current($"{name}-True-False");
        Check(Resolve() is null, "single saved account with mismatched CurrentAccountId");
    }

    private static LauncherAccount? ResolveSession(GameRegion region, string? pack, string config, string? executable = null)
        => LauncherAccount.Resolve(region, null, () => LauncherSession.Match(region, pack, config, executable));

    private static void CheckSoil(DirectoryInfo root, ProfileStore profiles)
    {
        const string name = "Fixture-User-01";
        var config = Path.Combine(root.FullName, "dalamudConfig.json");
        var settings = Path.Combine(root.FullName, "launcherConfig.json");
        LauncherAccount? Resolve() => ResolveSession(GameRegion.China, SoilPack, config);
        void Current(string id) => File.WriteAllText(settings, JsonSerializer.Serialize(new { Account = new { CurrentAccountID = id } }));
        Check(LauncherSession.Match(GameRegion.China, SoilPack, config, null) == new LauncherSession(Launcher.Soil, root.FullName),
            "Soil custom configuration directory");
        Check(Resolve() is null, "missing Soil settings");
        Current("Fixture|User|Sdo");
        Check(Resolve()?.Label == "Fixture|User", "Soil ID splits on the final separator");
        Current(name + "|Sdo");
        var sdo = RequireAccount(Resolve(), Launcher.Soil, GameRegion.China, LoginChannel.Standard, name + "|Sdo");
        CheckFresh(profiles, sdo);
        var saved = new Profile(sdo.Key, name, 52, 1767, true);
        profiles.Save(saved);
        Current(name + "|WeGame");
        var weGame = RequireAccount(Resolve(), Launcher.Soil, GameRegion.China, LoginChannel.WeGame, name + "|WeGame");
        CheckFresh(profiles, weGame);
        Check(profiles.Read(sdo.Key) == saved, "Soil channel switching preserves the Sdo settings");
        Check(ResolveSession(GameRegion.Global, SoilPack, config) is null, "international client cannot use Soil");
        Check(ResolveSession(GameRegion.China, "{}", config) is null, "unknown session cannot use Soil files");
        foreach (var id in new[] { "", name, "|Sdo", name + "|Other", name + "|sdo" })
        {
            Current(id);
            Check(Resolve() is null, "invalid Soil current account");
        }
        File.WriteAllText(settings, "{}");
        Check(Resolve() is null, "missing Soil current account");
    }

    private static void CheckSuper(DirectoryInfo root, ProfileStore profiles)
    {
        const string username = "Fixture-User-01"; // Also present in the QuickLauncher fixture.
        var executable = Path.Combine(root.FullName, "FFXIVSuperLauncher.exe");
        foreach (var region in new[] { GameRegion.Global, GameRegion.China })
        {
            var regionRoot = root.CreateSubdirectory(region == GameRegion.Global ? "ffxiv" : "ffxiv_cn");
            var config = Path.Combine(regionRoot.CreateSubdirectory("dalamud").FullName, "dalamudConfig.json");
            var settings = Path.Combine(regionRoot.FullName, "settings.json");
            LauncherAccount? Resolve() => ResolveSession(region, "{}", config, executable);
            Check(LauncherSession.Match(region, "{}", config, executable) == new LauncherSession(Launcher.Super, regionRoot.FullName),
                "SuperLauncher portable configuration for " + region);
            Check(Resolve() is null, "missing SuperLauncher settings for " + region);
            var row = new JsonObject { ["SteamAccount"] = true };
            var json = new JsonObject { ["Account"] = username, ["Accounts"] = new JsonObject { [username] = row } };
            File.WriteAllText(settings, json.ToJsonString());
            var standard = RequireAccount(Resolve(), Launcher.Super, region, LoginChannel.Standard, username);
            CheckFresh(profiles, standard);
            var saved = new Profile(standard.Key, username, region == GameRegion.China ? 52u : 11u, 406, true);
            profiles.Save(saved);

            row["SteamAccount"] = false;
            json["SteamAccount"] = true;
            File.WriteAllText(settings, json.ToJsonString());
            var channel = region == GameRegion.Global ? LoginChannel.Steam : LoginChannel.Standard;
            var active = RequireAccount(Resolve(), Launcher.Super, region, channel, username);
            if (region == GameRegion.Global)
                CheckFresh(profiles, active);
            Check(profiles.Read(standard.Key) == saved, "preserve selected SuperLauncher profile for " + region);

            json["Account"] = "Unsaved user";
            File.WriteAllText(settings, json.ToJsonString());
            Check(Resolve() is null, "SuperLauncher does not claim the sole account");
            json.Remove("Account");
            File.WriteAllText(settings, json.ToJsonString());
            Check(Resolve() is null, "missing SuperLauncher current account");
            var otherRegion = region == GameRegion.Global ? GameRegion.China : GameRegion.Global;
            Check(LauncherSession.Match(otherRegion, "{}", config, executable) is null, "SuperLauncher region mismatch");
            Check(LauncherSession.Match(region, "{}", config, null) is null, "missing portable executable");
            Check(LauncherSession.Match(region, "{}", config, Path.Combine(root.Parent!.FullName, "FFXIVSuperLauncher.exe")) is null,
                "different portable root");
            Check(LauncherSession.Match(region, """{"Unrelated":true}""", config, executable) is null,
                "different diagnostics at a valid portable path");
        }
    }

    private static LauncherAccount RequireAccount(LauncherAccount? account, Launcher launcher, GameRegion region,
        LoginChannel channel, string identifier)
    {
        var expected = AccountKey.Create(launcher, region, channel, identifier);
        if (account is null || account.Key != expected)
            throw new InvalidOperationException($"Unexpected {launcher} account for {region} / {channel}.");
        return account;
    }

    private static void CheckFresh(ProfileStore profiles, LauncherAccount account)
    {
        var existing = profiles.Read(account.Key);
        var defaults = new Profile(account.Key, account.Label);
        Check(existing is null && !defaults.AutoLogin && defaults.DataCenter == 0 && defaults.World == 0 &&
            defaults.CharacterSlot == 1, "new account has its own default settings");
    }

    private static void Check(bool success, string scenario)
    {
        if (!success)
            throw new InvalidOperationException($"Launcher account check failed: {scenario}.");
    }
}
