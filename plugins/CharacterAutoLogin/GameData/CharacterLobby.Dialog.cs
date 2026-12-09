using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace CharacterAutoLogin.GameData;

internal sealed unsafe partial class CharacterLobby
{
    // AgentLobby receives the character login decision as event kind 3.
    private const ulong CharacterLoginEvent = 3;

    public bool TryDismissError()
    {
        var dialog = Ready("Dialogue");
        return dialog != null && ClickRegisteredButton(dialog, dialog->GetNodeById(4));
    }

    public LoginReply RespondToLogin(string world, int slot)
    {
        var menu = Ready("SelectYesno");
        if (menu == null || IsBlocked || IsWorldListVisible || slot is < 0 or > 7)
            return LoginReply.None;

        var module = RaptureAtkModule.Instance();
        var lobby = AgentLobby.Instance();
        var callbackId = menu->ParentId != 0 ? menu->ParentId : menu->Id;
        if (module == null || lobby == null ||
            !module->AddonCallbackMapping.TryGetValue(callbackId, out var entry, false) ||
            entry.AgentInterface != (AgentInterface*)lobby || entry.EventKind != CharacterLoginEvent)
            return LoginReply.None;

        var reply = DecideLoginReply(world, ReadCurrentWorld(), ReadSelectedCharacter(), ReadCharacterName(slot));
        if (reply == LoginReply.None)
            return reply;
        var confirm = reply == LoginReply.Confirm;
        var dialog = (AddonSelectYesno*)menu;
        var button = confirm ? dialog->YesButton : dialog->NoButton;
        if (button == null || button->OwnerNode == null || !EnabledButton(&button->OwnerNode->AtkResNode))
            return LoginReply.None;

        var value = new AtkValue { Type = AtkValueType.Int, Int = confirm ? 0 : 1 };
        menu->FireCallback(1, &value, close: true);
        return reply;
    }

    internal static LoginReply DecideLoginReply(string world, string? currentWorld, string? selected, string? target)
    {
        if (currentWorld is null || selected is null)
            return LoginReply.None;
        if (!world.Equals(currentWorld, StringComparison.OrdinalIgnoreCase))
            return LoginReply.Cancel;
        if (target is null)
            return LoginReply.None;
        return selected == target ? LoginReply.Confirm : LoginReply.Cancel;
    }
}
