namespace CharacterAutoLogin.Accounts;

internal sealed record LauncherAccount(AccountKey Key, string Label)
{
    public static LauncherAccount? Resolve(GameRegion region, string? stellarUid, Func<LauncherSession?> getSession)
    {
        if (!string.IsNullOrEmpty(stellarUid))
        {
            var key = AccountKey.Create(Launcher.Stellar, region, LoginChannel.Standard, stellarUid);
            return key is { } stellarKey ? new(stellarKey, "FFXIVStellarLauncher") : null;
        }

        var session = getSession();
        return session?.Launcher switch
        {
            Launcher.Quick when region == GameRegion.Global => QuickAccounts.ReadCurrent(session.Directory),
            Launcher.Soil when region == GameRegion.China => SoilAccounts.ReadCurrent(session.Directory),
            Launcher.Super => SuperAccounts.ReadCurrent(session.Directory, region),
            _ => null,
        };
    }
}
