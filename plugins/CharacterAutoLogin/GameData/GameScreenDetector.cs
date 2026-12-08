using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin.Services;

namespace CharacterAutoLogin.GameData;

internal sealed class GameScreenDetector(IClientState clientState, IGameGui gameGui, ICondition condition)
{
    public GameScreen? Read()
    {
        var loggedIn = clientState.IsLoggedIn;
        if (IsVisible("Dialogue"))
            return GameScreen.Error;

        // The title-screen attract movie can play before character conditions exist.
        if (!loggedIn && IsVisible("MovieStaffList"))
            return GameScreen.Movie;

        if (condition[ConditionFlag.BetweenAreas] || condition[ConditionFlag.BetweenAreas51])
            return null;

        if (loggedIn)
            return GameScreen.InGame;

        if (IsVisible("_CharaSelectListMenu") || IsVisible("_CharaSelectWorldServer") ||
            IsVisible("_CharaSelectReturn") || IsVisible("_CharaMakeReturn"))
            return GameScreen.CharacterScreen;

        if (IsVisible("_TitleMenu") || IsVisible("TitleDCWorldMap"))
            return GameScreen.MainMenuScreen;

        return null;
    }

    private bool IsVisible(string name)
    {
        var addon = gameGui.GetAddonByName(name);
        return !addon.IsNull && addon.IsReady && addon.IsVisible;
    }
}
