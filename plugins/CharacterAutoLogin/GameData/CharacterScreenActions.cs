using CharacterAutoLogin.Accounts;

namespace CharacterAutoLogin.GameData;

internal enum WorldSelectionResult { None, Scrolled, Selected }

internal interface ICharacterLobby
{
    bool IsWorldListVisible { get; }
    bool IsBlocked { get; }
    bool IsYesnoVisible { get; }
    string? ReadCurrentWorld();
    string? ReadCharacterName(int slot);
    string? ReadSelectedCharacter();
    bool TryReturnToTitle();
    bool TryOpenWorldList();
    bool TryCloseWorldList();
    WorldSelectionResult TrySelectWorld(GameRegion region, uint worldId, string world);
    bool TrySelectCharacter(string world, int slot);
    bool TryRespondToLogin(string world, int slot, bool confirm);
}

internal sealed class CharacterScreenActions(ICharacterLobby lobby, Func<string, uint?> getWorldCenter)
{
    private enum LobbyAction { None, ReturnToTitle, OpenWorldList, SelectWorld, CloseWorldList, SelectCharacter, Cancel, Confirm }

    private (string? Account, GameRegion Region, uint WorldId, string? World, int Index, uint Center) target;
    private LobbyAction lastSent;
    private bool answeredDialog;
    private long retryAt;
    private long nextCheck;

    public bool Update(bool running, GameScreen? screen, string? account, string? world,
        int characterIndex, bool canAct, long now, uint dataCenter, GameRegion region, uint worldId)
    {
        if (!running || screen is GameScreen.InGame or GameScreen.MainMenuScreen or GameScreen.Movie)
        {
            target = default;
            lastSent = LobbyAction.None;
            answeredDialog = false;
            nextCheck = 0;
            return false;
        }

        if (screen == GameScreen.Error && lastSent == LobbyAction.Confirm)
            retryAt = Math.Max(retryAt, now + 5000);
        if (screen != GameScreen.CharacterScreen)
            return false;

        var selection = (account, region, worldId, world, characterIndex, dataCenter);
        if (target != selection)
        {
            target = selection;
            lastSent = LobbyAction.None;
            answeredDialog = false;
            nextCheck = 0;
        }

        if (account is null || dataCenter == 0 || now < nextCheck ||
            (region == GameRegion.China && (world is null || worldId == 0)))
            return false;

        var yesnoVisible = lobby.IsYesnoVisible;
        if (!yesnoVisible)
            answeredDialog = false;
        if (!canAct || answeredDialog)
            return false;

        nextCheck = now + 200;
        if (lobby.IsBlocked)
        {
            // A long login queue can outlast the original grace period. Allow time to enter the world.
            if (lastSent == LobbyAction.Confirm)
                retryAt = Math.Max(retryAt, now + 5000);
            return false;
        }

        var slot = characterIndex - 1;
        var action = NextAction(region, world, slot, dataCenter, yesnoVisible);
        if (action == LobbyAction.None || action == lastSent && now < retryAt &&
            action is not (LobbyAction.Confirm or LobbyAction.Cancel))
            return false;

        // The world selector disappears before node 8 updates. Login confirmation also precedes zoning.
        if (now < retryAt && (lastSent == LobbyAction.SelectWorld && action == LobbyAction.OpenWorldList ||
                              lastSent == LobbyAction.Confirm && action == LobbyAction.SelectCharacter))
            return false;

        // Scrolling moves the list but leaves the actual world selection pending.
        var selectionResult = action == LobbyAction.SelectWorld && world != null
            ? lobby.TrySelectWorld(region, worldId, world)
            : WorldSelectionResult.None;
        if (selectionResult == WorldSelectionResult.Scrolled)
            return true;

        var sent = action switch
        {
            LobbyAction.ReturnToTitle => lobby.TryReturnToTitle(),
            LobbyAction.OpenWorldList => lobby.TryOpenWorldList(),
            LobbyAction.CloseWorldList => lobby.TryCloseWorldList(),
            _ when world is null => false,
            LobbyAction.SelectWorld => selectionResult == WorldSelectionResult.Selected,
            LobbyAction.SelectCharacter => lobby.TrySelectCharacter(world, slot),
            LobbyAction.Cancel => lobby.TryRespondToLogin(world, slot, false),
            LobbyAction.Confirm => lobby.TryRespondToLogin(world, slot, true),
            _ => false,
        };
        if (sent)
        {
            lastSent = action;
            answeredDialog = action is LobbyAction.Confirm or LobbyAction.Cancel;
            retryAt = now + (action == LobbyAction.Confirm ? 15000 : 5000);
        }
        return sent;
    }

    private LobbyAction NextAction(GameRegion region, string? world, int slot, uint center, bool yesnoVisible)
    {
        var current = lobby.ReadCurrentWorld();
        var listOpen = lobby.IsWorldListVisible;
        if (region == GameRegion.Global)
        {
            if (current is null || getWorldCenter(current) is not { } currentCenter)
                return LobbyAction.None;
            if (currentCenter != center)
            {
                if (yesnoVisible)
                    return LobbyAction.None;
                return listOpen ? LobbyAction.CloseWorldList : LobbyAction.ReturnToTitle;
            }
        }
        if (world is null || (current is null && !listOpen))
            return LobbyAction.None;

        if (!string.Equals(current, world, StringComparison.OrdinalIgnoreCase))
        {
            if (yesnoVisible)
                return LobbyAction.None;
            return listOpen ? LobbyAction.SelectWorld : LobbyAction.OpenWorldList;
        }

        if (listOpen)
            return yesnoVisible ? LobbyAction.None : LobbyAction.CloseWorldList;
        if (slot is < 0 or > 7 || lobby.ReadCharacterName(slot) is not { } expected)
            return LobbyAction.None;
        if (!yesnoVisible)
            return LobbyAction.SelectCharacter;

        var selected = lobby.ReadSelectedCharacter();
        if (selected is null)
            return LobbyAction.None;
        return selected == expected ? LobbyAction.Confirm : LobbyAction.Cancel;
    }
}
