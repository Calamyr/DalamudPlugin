using Dalamud.Game.ClientState.Conditions;
using FFXIVClientStructs.FFXIV.Client.System.String;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Lumina.Excel;
using static CharacterAutoCreate.NativeCreationUi;

namespace CharacterAutoCreate;

internal sealed unsafe partial class CreationFinish
{
    private long idleSince;
    private long nextSkipRequest;
    private uint answeredSkipId;
    private ushort? answeredMenu;
    private long nextLogoutRequest;
    private long logoutPromptUntil;
    internal long LastOpeningAction { get; private set; }

    private void ResetDeparture()
    {
        idleSince = 0;
        LastOpeningAction = 0;
        nextSkipRequest = logoutPromptUntil = 0;
        answeredSkipId = 0;
        answeredMenu = null;
        nextLogoutRequest = 0;
    }

    private void OpeningAction(int delay)
    {
        LastOpeningAction = Environment.TickCount64;
        Sent(delay);
    }

    internal bool ReturnToList()
    {
        if (IsAtListOrTitle) return true;
        if (client.IsLoggedIn || !Ready) return false;
        var yesno = Window("SelectYesno");
        var dialog = Window("Dialogue");
        var ok = Window("SelectOk");
        var worldPrompt = Window(WorldPrompt);
        var importPrompt = Window("CharaMakeDataImportDialog");
        bool sent = false;
        if (yesno == null) answeredReturnDialog = null;
        if (dialog != null || ok != null || worldPrompt != null || importPrompt != null)
            returnRequestExpires = 0;
        if (dialog != null || ok != null)
        {
            // Close the lobby error first. The Quit button belongs to the obscured screen.
            if (ClassifyLobbyError(dialog, ok) is FinishOutcome.DataCenterDailyLimit or FinishOutcome.WorldUnavailable
                or FinishOutcome.CharacterLimit or FinishOutcome.NameRejected)
                sent = DismissLobbyError(dialog, ok);
        }
        else if (yesno != null)
        {
            if (answeredReturnDialog == yesno->Id) return false;
            var dialogId = yesno->Id;
            // Only the Quit button we dispatched can authorize a Yes here. Dismiss
            // other creation confirmations first, including an outstanding name submission.
            if (returnRequestExpires > Environment.TickCount64 && confirmedName == null)
                sent = RespondYesno(yesno, 0);
            else if (Open("_CharaSelectListMenu") || Open("_CharaMakeReturn") || Open("_CharaMakeFeature") ||
                     Open(NameWindow) || confirmedName != null)
                sent = RespondYesno(yesno, 1);
            if (sent)
            {
                answeredReturnDialog = dialogId;
                returnRequestExpires = 0;
                confirmedName = null;
            }
        }
        else if (worldPrompt != null)
        {
            var prompt = ReadText(worldPrompt, 2);
            if (SameText(prompt, LobbyText(31))) sent = Click(worldPrompt, 3);
            else if (SameText(prompt, LobbyText(63))) sent = DismissUnavailableWorld(worldPrompt);
            else if (SameText(ReadText(worldPrompt, 4) ?? ReadText(worldPrompt, 4, 2), LobbyText(2046)))
                sent = Click(worldPrompt, 4);
        }
        else if (importPrompt != null) sent = Click(importPrompt, 6);
        else if (Open("CharaMakeDataImport")) sent = Click(Window("CharaMakeDataImport"), 8, 7);
        // The editor may close a frame before its final confirmation opens. Wait
        // for that outstanding modal before sending Quit, so their replies cannot cross.
        else if ((confirmedName == null || submitted) && returnRequestExpires <= Environment.TickCount64 &&
                 Click(Window("_CharaMakeReturn"), 4))
        {
            returnRequestExpires = Environment.TickCount64 + 5000;
            confirmedName = null;
            sent = true;
        }
        if (sent) Sent(1000);
        return false;
    }

    private bool DismissUnavailableWorld(AtkUnitBase* prompt)
    {
        // This addon reuses the same two buttons for several different questions.
        for (uint id = 4; id >= 3; id--)
        {
            var label = ReadText(prompt, id) ?? ReadText(prompt, id, 2);
            if (SameText(label, LobbyText(2046)) || SameText(label, LobbyText(2047)) ||
                SameText(label, LobbyText(16)) ||
                (SameText(label, LobbyText(15)) && Resolve(prompt, id == 3 ? 4u : 3u) == null))
                return Click(prompt, id);
        }
        return false;
    }

    private AtkUnitBase* OpeningWindow(string name, uint id = 0)
    {
        // The game numbers loaded instances from 1, including hidden ones.
        for (int index = 1; index <= 256; index++)
        {
            var addon = (AtkUnitBase*)gui.GetAddonByName(name, index).Address;
            if (addon == null) break;
            if (addon->IsReady && addon->IsVisible && (id == 0 || addon->Id == id)) return addon;
        }
        return null;
    }

    // The opening starts before IsLoggedIn or LocalPlayer necessarily becomes available.
    internal bool AdvanceOpening()
    {
        if (Open("_TitleMenu") || Open("_CharaSelectListMenu") || Open("_CharaMakeReturn") || Open(NameWindow))
            return false;
        if (OpeningWindow("SelectOk") != null || OpeningWindow("Dialogue") != null ||
            OpeningWindow("SelectYesno") != null || OpeningWindow("CutSceneSelectString") != null) return true;

        var options = OpeningWindow("SelectString");
        var subtitle = OpeningWindow("TalkSubtitle") != null;
#if !NET9_0
        if (options != null || subtitle)
        {
            var cutscene = AgentCutscene.Instance();
            if (cutscene != null && cutscene->SkipDialogAddonId != 0)
            {
                var id = cutscene->SkipDialogAddonId;
                var skip = OpeningWindow("SelectString", id);
                if (skip != null && answeredSkipId != id && Ready && cutscene->SkipCallback != null &&
                    OpeningChoices(skip) != null && Callback(skip, true, 0))
                {
                    answeredSkipId = id;
                    OpeningAction(500);
                }
                return true;
            }
            answeredSkipId = 0;
            // This is the native Esc path. The game supplies a callback only while the scene is skippable.
            if (subtitle && options == null && cutscene != null && cutscene->TalkAutoMessageSettingAddonId == 0 &&
                !movie.HandlingEscape && Ready && Environment.TickCount64 >= nextSkipRequest)
            {
                var ui = UIModule.Instance();
                var input = ui == null ? null : ui->GetUIInputModule();
                if (input != null && input->CutsceneSkipCallback != null)
                {
                    nextSkipRequest = Environment.TickCount64 + 1200;
                    if (cutscene->OpenSkipDialog(input->CutsceneSkipCallback)) return true;
                }
            }
        }
        else answeredSkipId = 0;
#endif
        if (options != null)
        {
            if (Ready && SelectOpeningControlScheme(options)) OpeningAction(500);
            return true;
        }
        answeredMenu = null;
        var talk = OpeningWindow("Talk");
        if (talk == null) return subtitle;
        if (Ready)
        {
            talk->FireCallback(0, null, true);
            OpeningAction(500);
        }
        return true;
    }

    private static AtkComponentList* OpeningChoices(AtkUnitBase* options)
    {
        var node = Resolve(options, 3);
        var list = node == null ? null : node->GetAsAtkComponentList();
        if (list == null || list->ListLength != 2 || (node->NodeFlags & NodeFlags.Enabled) == 0 ||
            list->GetItemDisabledState(0)) return null;
        var row = list->GetItemRenderer(0);
        return row != null && row->ListItemIndex == 0 && row->OwnerNode != null && Visible(&row->OwnerNode->AtkResNode)
            ? list : null;
    }

    private bool SelectOpeningControlScheme(AtkUnitBase* options)
    {
        var id = options->Id;
        if (answeredMenu == id) return false;
        var sheet = client.TerritoryType switch
        {
            181 => "opening/OpeningLimsaLominsa", 182 => "opening/OpeningUldah",
            183 => "opening/OpeningGridania", _ => null,
        };
        if (sheet == null) return false;
        var list = OpeningChoices(options);
        if (list == null) return false;
        var label = list->GetItemLabel(0);
        if (label.Value == null || !data.GetExcelSheet<RawRow>(name: sheet)
                .TryGetRow(client.TerritoryType == 182 ? 9u : 12u, out var keyboard) ||
            !SameText(label.ToString(), keyboard.ReadStringColumn(1).ExtractText())) return false;
        list->DispatchItemEvent(0, AtkEventType.ListItemClick);
        answeredMenu = id;
        return true;
    }

    internal bool LeaveGame()
    {
        var now = Environment.TickCount64;
        var yesno = Window("SelectYesno");
        if (yesno != null)
        {
            idleSince = 0;
            if (HasConfirmationCheckbox(yesno)) return false;
            if (now < logoutPromptUntil)
            {
                if (RespondYesno(yesno, 0))
                {
                    nextLogoutRequest = now + 7000;
                    logoutPromptUntil = 0;
                }
            }
            return false;
        }
        if (AdvanceOpening())
        {
            idleSince = 0;
            logoutPromptUntil = 0;
            return false;
        }
        if (!client.IsLoggedIn)
        {
            if (!IsAtListOrTitle) return false;
            if (Open("_TitleMenu")) return true;
            // A resumed queue can already be on the character list. Finish returning to the title.
            if (Ready && Click(Window("_CharaSelectReturn"), 4))
            {
                logoutPromptUntil = Environment.TickCount64 + 15_000;
                Sent(1000);
            }
            return false;
        }
        if (condition[ConditionFlag.LoggingOut] || condition[ConditionFlag.BetweenAreas] || condition[ConditionFlag.BetweenAreas51])
        {
            idleSince = 0;
            return false;
        }
        // Allow the next welcome dialogue to open before considering the player idle.
        if (idleSince == 0) idleSince = now;
        if (now - idleSince < 2000 || now < nextLogoutRequest) return false;
        var ui = UIModule.Instance();
        if (ui != null)
        {
            using var command = new Utf8String("/logout");
            ui->ProcessChatBoxEntry(&command);
            nextLogoutRequest = now + 7000;
            logoutPromptUntil = now + 15_000;
        }
        return false;
    }
}
