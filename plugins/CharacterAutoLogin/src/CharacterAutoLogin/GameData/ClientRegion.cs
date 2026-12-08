using FFXIVClientStructs.FFXIV.Client.System.Framework;
using CharacterAutoLogin.Accounts;

namespace CharacterAutoLogin.GameData;

internal static class ClientRegion
{
    public static unsafe GameRegion? Read()
    {
        var framework = Framework.Instance();
        if (framework == null)
            return null;

        return framework->Region switch
        {
            1 => GameRegion.Global,
            4 => GameRegion.China,
            _ => null,
        };
    }
}
