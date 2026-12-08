using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace CharacterAutoLogin.GameData;

internal sealed unsafe partial class CharacterLobby
{
    private const uint CharacterLoginPrompt = 25; // Lobby sheet, lstr1 = selected character's name.

    public bool TryDismissError()
    {
        var dialog = Ready("Dialogue");
        return dialog != null && ClickRegisteredButton(dialog, dialog->GetNodeById(4));
    }

    public bool TryRespondToLogin(string world, int slot, bool confirm)
    {
        var menu = Ready("SelectYesno");
        if (menu == null || IsBlocked || IsWorldListVisible ||
            !string.Equals(world, ReadCurrentWorld(), StringComparison.OrdinalIgnoreCase))
            return false;

        var target = ReadCharacterName(slot);
        var selected = ReadSelectedCharacter();
        if (target is null || selected is null || confirm != string.Equals(target, selected, StringComparison.Ordinal))
            return false;

        var dialog = (AddonSelectYesno*)menu;
        var prompt = ReadText(dialog->PromptText);
        if (prompt is null)
            return false;

        var expected = textEvaluator.EvaluateFromLobby(CharacterLoginPrompt, [selected], clientLanguage).ExtractText();
        if (string.IsNullOrWhiteSpace(expected) ||
            !string.Equals(NormalizePrompt(prompt), NormalizePrompt(expected), StringComparison.Ordinal))
            return false;

        var button = confirm ? dialog->YesButton : dialog->NoButton;
        var node = menu->GetNodeById(confirm ? 8u : 11u);
        if (button == null || button->OwnerNode == null || node != &button->OwnerNode->AtkResNode || !EnabledButton(node))
            return false;

        var value = new AtkValue { Type = AtkValueType.Int, Int = confirm ? 0 : 1 };
        menu->FireCallback(1, &value, close: true);
        return true;
    }

    // Game text nodes may render a line break or a nonbreaking space as regular whitespace.
    private static string NormalizePrompt(string value) =>
        string.Join(" ", value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
