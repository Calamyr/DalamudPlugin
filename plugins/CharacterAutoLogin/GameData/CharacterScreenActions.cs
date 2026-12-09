using CharacterAutoLogin.Accounts;

namespace CharacterAutoLogin.GameData;

internal enum WorldSelectionResult { None, Scrolled, Selected }
internal enum LoginReply { None, Cancel, Confirm }

internal interface ICharacterLobby
{
    bool IsWorldListVisible { get; }
    bool IsBlocked { get; }
    bool IsYesnoVisible { get; }
    string? ReadCurrentWorld();
    string? ReadCharacterName(int slot);
    bool TryReturnToTitle();
    bool TryOpenWorldList();
    bool TryCloseWorldList();
    WorldSelectionResult TrySelectWorld(GameRegion region, uint worldId, string world);
    bool TrySelectCharacter(string world, int slot);
    LoginReply RespondToLogin(string world, int slot);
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
            retryAt = 0;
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
        if (yesnoVisible)
        {
            if (world is null || slot is < 0 or > 7 || lobby.IsWorldListVisible)
                return false;
            var reply = lobby.RespondToLogin(world, slot);
            if (reply == LoginReply.None)
                return false;
            answeredDialog = true;
            lastSent = reply == LoginReply.Confirm ? LobbyAction.Confirm : LobbyAction.Cancel;
            retryAt = now + (reply == LoginReply.Confirm ? 15000 : 5000);
            return true;
        }

        var action = NextAction(region, world, slot, dataCenter);
        if (action == LobbyAction.None || action == lastSent && now < retryAt)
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
            _ => false,
        };
        if (sent)
        {
            lastSent = action;
            retryAt = now + 5000;
        }
        return sent;
    }

    private LobbyAction NextAction(GameRegion region, string? world, int slot, uint center)
    {
        var current = lobby.ReadCurrentWorld();
        var listOpen = lobby.IsWorldListVisible;
        if (region == GameRegion.Global)
        {
            if (current is null || getWorldCenter(current) is not { } currentCenter)
                return LobbyAction.None;
            if (currentCenter != center)
                return listOpen ? LobbyAction.CloseWorldList : LobbyAction.ReturnToTitle;
        }
        if (world is null || (current is null && !listOpen))
            return LobbyAction.None;

        if (!string.Equals(current, world, StringComparison.OrdinalIgnoreCase))
            return listOpen ? LobbyAction.SelectWorld : LobbyAction.OpenWorldList;

        if (listOpen)
            return LobbyAction.CloseWorldList;
        if (slot is < 0 or > 7 || lobby.ReadCharacterName(slot) is null)
            return LobbyAction.None;
        return LobbyAction.SelectCharacter;
    }
}
