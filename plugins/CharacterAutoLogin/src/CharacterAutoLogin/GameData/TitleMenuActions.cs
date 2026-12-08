using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Component.GUI;
using CharacterAutoLogin.Accounts;

namespace CharacterAutoLogin.GameData;

internal sealed unsafe class TitleMenuActions(IGameGui gui, IPluginLog log)
{
    private bool menuSent;
    private bool connectSent;

    public bool Update(bool running, GameScreen? screen, Profile? profile, bool canAct)
    {
        if (!running || screen is GameScreen.InGame or GameScreen.CharacterScreen or GameScreen.Movie or GameScreen.Error)
        {
            menuSent = false;
            connectSent = false;
            return false;
        }

        if (screen != GameScreen.MainMenuScreen || profile is null || connectSent || !canAct)
            return false;

        var region = ClientRegion.Read();
        if (region != profile.Key.Region || Visible("SelectYesno") != null || Visible("SelectOk") != null)
            return false;

        var map = Visible("TitleDCWorldMap");
        if (map != null)
        {
            menuSent = true;
            if (region == GameRegion.Global && map->IsReady && profile.DataCenter is >= 1 and <= 11)
            {
                connectSent = true;
                Connect(map, (int)profile.DataCenter);
                log.Information("Requested connection to data center {DataCenter}.", profile.DataCenter);
                return true;
            }
            return false;
        }

        if (menuSent)
            return false;
        var menu = Visible("_TitleMenu");
        if (menu == null || !menu->IsReady)
            return false;

        var command = region == GameRegion.Global ? 5 : 4;
        var value = new AtkValue { Type = AtkValueType.Int, Int = command };
        menuSent = true;
        menu->FireCallback(1, &value, false);
        log.Information("Sent title command {Command} on {Region}.", command, region);
        return true;
    }

    private AtkUnitBase* Visible(string name)
    {
        var addon = gui.GetAddonByName(name);
        return !addon.IsNull && addon.IsVisible ? (AtkUnitBase*)addon.Address : null;
    }

    private void Connect(AtkUnitBase* map, int lobbyId)
    {
        AtkValue* values = stackalloc AtkValue[2];
        values[0] = new AtkValue { Type = AtkValueType.Int, Int = 17 };
        values[1] = new AtkValue { Type = AtkValueType.Int, Int = lobbyId };
        map->Hide(true, true, 0);
        var background = Visible("TitleDCWorldMapBg");
        if (background != null)
            background->Hide(true, true, 0);
        map->FireCallback(2, values, false);
        if (gui.GetAddonByName("TitleDCWorldMap").Address == (nint)map)
            map->Close(true);
    }
}
