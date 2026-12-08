using System.Security.Cryptography;
using System.Text;

namespace CharacterAutoLogin.Accounts;

internal enum Launcher { Stellar, Quick, Super, Soil }
internal enum GameRegion { Global, China }
internal enum LoginChannel { Standard, Steam, WeGame }

internal readonly record struct AccountKey(Launcher Launcher, GameRegion Region, string Fingerprint)
{
    public static AccountKey? Create(Launcher launcher, GameRegion region, LoginChannel channel, string input)
    {
        if (string.IsNullOrWhiteSpace(input) ||
            launcher == Launcher.Quick && region != GameRegion.Global ||
            launcher == Launcher.Soil && region != GameRegion.China)
            return null;

        var identifier = input.Trim();
        if (launcher == Launcher.Stellar)
        {
            if (!Guid.TryParse(identifier, out var uid) || uid == Guid.Empty)
                return null;
            identifier = uid.ToString("N");
        }

        if (launcher == Launcher.Quick)
            identifier = identifier.ToLowerInvariant();

        var fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            $"{launcher}\n{region}\n{channel}\n{identifier}")));
        return new AccountKey(launcher, region, fingerprint);
    }
}
