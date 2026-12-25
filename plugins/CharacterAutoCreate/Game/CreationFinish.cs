using System.Text.RegularExpressions;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Lumina.Excel.Sheets;
using static CharacterAutoCreate.NativeCreationUi;

namespace CharacterAutoCreate;

internal enum FinishOutcome
{
    None, SelectingWorld, Naming, Submitted, WorldUnavailable, CharacterLimit, DataCenterDailyLimit, NameRejected, LoginQueue, Blocked,
}

internal sealed unsafe partial class CreationFinish(IGameGui gui, IDataManager data, IClientState client,
    ICondition condition, CreationMovieEscape movie)
{
    private const string WorldWindow = "_CharaMakeWorldServer";
    private const string WorldPrompt = "CharaMakeSelectYesNo";
    private const string NameWindow = "_CharaMakeCharaName";
    private string? confirmedWorld;
    private string? confirmedName;
    private bool submitted;
    private bool handledNameRejection;
    private long returnRequestExpires;
    private ushort? answeredReturnDialog;
    private long nextAction;
    private readonly HashSet<int> readWorldRows = [];

    private AtkUnitBase* Window(string name) => Find(gui, name);
    private bool Open(string name) => Window(name) != null;

    internal bool IsAtListOrTitle => !client.IsLoggedIn && (Open("_CharaSelectListMenu") || Open("_TitleMenu")) &&
        !Open("_CharaMakeReturn") && !Open("_CharaMakeProgress") && !Open(WorldWindow) && !Open(WorldPrompt) &&
        !Open("Dialogue") && !Open("SelectYesno") && !Open("SelectOk") &&
        !Open(NameWindow) && !Open("CharaMakeDataImport") && !Open("CharaMakeDataImportDialog");

    internal bool ReturnedAfterNameRejection => handledNameRejection && Ready && IsAtListOrTitle;

    internal void Reset()
    {
        confirmedWorld = null;
        confirmedName = null;
        submitted = handledNameRejection = false;
        returnRequestExpires = 0;
        answeredReturnDialog = null;
        nextAction = 0;
        readWorldRows.Clear();
        ResetDeparture();
    }

    internal void RestoreSubmission(string world)
    {
        confirmedWorld = world;
        submitted = true;
    }

    private bool Ready => Environment.TickCount64 >= nextAction;
    private void Sent(int milliseconds = 600) => nextAction = Environment.TickCount64 + milliseconds;

    private string LobbyText(uint id) =>
        data.GetExcelSheet<Lobby>(data.Language).TryGetRow(id, out var row) ? row.Text.ExtractText() : "";
    private string ErrorText(uint id) =>
        data.GetExcelSheet<Error>(data.Language).TryGetRow(id, out var row) ? row.Unknown0.ExtractText() : "";

    // Word wrapping can insert line breaks even in the middle of a localized phrase.
    private static string Compact(string? value) => Regex.Replace(value ?? "", @"[\s\u00AD]+", "");
    private static bool SameText(string? text, string expected) =>
        !string.IsNullOrWhiteSpace(expected) && Compact(text) == Compact(expected);

    internal FinishOutcome Update(string world, string name, CharacterNameStyle style, System.Action beforeSubmit)
    {
        var result = PollSubmission();
        if (result != FinishOutcome.None) return result;
        var yesno = Window("SelectYesno");
        if (yesno != null)
        {
            if (Open("_CharaSelectListMenu") || Open("_CharaMakeFeature"))
                return FinishOutcome.None;
            if (submitted) return FinishOutcome.Submitted;
            if (confirmedName == null || confirmedName != name || !WorldMatches(confirmedWorld, world))
                return FinishOutcome.Blocked;
            var button = ((AddonSelectYesno*)yesno)->YesButton;
            if (!Ready || button == null || !button->IsEnabled || button->OwnerNode == null ||
                Resolve(yesno, 8) != &button->OwnerNode->AtkResNode)
                return FinishOutcome.Naming;

            // Track the submission before the native response can close the dialog.
            beforeSubmit();
            submitted = true;
            RespondYesno(yesno, 0);
            Sent();
            return FinishOutcome.Submitted;
        }
        if (submitted) return FinishOutcome.Submitted;
        var prompt = Window(WorldPrompt);
        if (prompt != null) return ChooseStartingWorld(prompt, world);
        var picker = Window(WorldWindow);
        if (picker != null) return SelectWorld(picker, world);
        var editor = Window(NameWindow);
        if (editor == null) return FinishOutcome.None;
        if (!WorldMatches(confirmedWorld, world)) return FinishOutcome.Blocked;
        if (Ready) EnterName(editor, name, style);
        return FinishOutcome.Naming;
    }

    internal FinishOutcome PollSubmission()
    {
        var dialog = Window("Dialogue");
        var ok = Window("SelectOk");
        if (dialog == null && ok == null) return FinishOutcome.None;
        var result = ClassifyLobbyError(dialog, ok);
        if (result != FinishOutcome.NameRejected) return result;
        if (!Ready || !DismissLobbyError(dialog, ok)) return FinishOutcome.Naming;
        Sent();
        // The dialog can linger or reappear. Retry OK, but reject only one name per submission.
        if (handledNameRejection) return FinishOutcome.Naming;
        handledNameRejection = true;
        confirmedName = null;
        submitted = false;
        return FinishOutcome.NameRejected;
    }

    private FinishOutcome ClassifyLobbyError(AtkUnitBase* dialog, AtkUnitBase* ok)
    {
        var prompt = dialog != null ? ReadText(dialog, 3) : Text(((AddonSelectOk*)ok)->PromptText);
        // The same numeric lobby code can accompany unrelated errors. Only the
        // localized message body identifies a rejection or a creation limit.
        if (string.IsNullOrWhiteSpace(prompt)) return FinishOutcome.Naming;
        if (SameText(prompt, ErrorText(13004))) return FinishOutcome.NameRejected;
        if (SameText(prompt, ErrorText(13212))) return FinishOutcome.DataCenterDailyLimit;
        // The dynamic part of Error 13206 is the current numeric queue position.
        if (dialog == null && SameText(Regex.Replace(prompt ?? "", @"\d+(?:[,.\s’']\d+)*", ""), ErrorText(13206)))
            return FinishOutcome.LoginQueue;
        if (SameText(prompt, LobbyText(63)) || SameText(prompt, ErrorText(13202)))
            return FinishOutcome.WorldUnavailable;
        if (SameText(prompt, LobbyText(60)) || SameText(prompt, LobbyText(61)) || SameText(prompt, LobbyText(62)) ||
            SameText(prompt, ErrorText(13203)) || SameText(prompt, ErrorText(13204)))
            return FinishOutcome.CharacterLimit;
        return FinishOutcome.Blocked;
    }

    private static bool DismissLobbyError(AtkUnitBase* dialog, AtkUnitBase* ok)
    {
        if (dialog != null) return Click(dialog, 4);
        var button = ((AddonSelectOk*)ok)->OkButton;
        return button != null && button->OwnerNode != null && Click(ok, button->OwnerNode->NodeId);
    }

    private FinishOutcome ChooseStartingWorld(AtkUnitBase* prompt, string world)
    {
        var text = ReadText(prompt, 2) ?? "";
        if (SameText(text, LobbyText(63))) return FinishOutcome.WorldUnavailable;
        if (!Ready) return FinishOutcome.SelectingWorld;
        var template = LobbyText(2045);
        // Only accept the offered world when removing its name reproduces the game's prompt.
        bool offeredTarget = false;
        if (!string.IsNullOrWhiteSpace(world))
        {
            var offer = Regex.Match(text, Regex.Escape(world) + @"(?:\s*\([^()\r\n]+\)|\s*（[^（）\r\n]+）)?", RegexOptions.IgnoreCase);
            offeredTarget = offer.Success && SameText(text.Remove(offer.Index, offer.Length), template);
        }
        if (!offeredTarget && !SameText(ReadText(prompt, 4) ?? ReadText(prompt, 4, 2), LobbyText(2046)))
            return FinishOutcome.Blocked;
        if (Click(prompt, offeredTarget ? 3u : 4u))
        {
            confirmedWorld = offeredTarget ? world : null;
            Sent();
        }
        return FinishOutcome.SelectingWorld;
    }

    private static bool WorldMatches(string? label, string target)
    {
        if (string.IsNullOrWhiteSpace(label)) return false;
        int suffix = label.IndexOfAny(['(', '（']);
        var name = suffix < 0 ? label : label[..suffix];
        return name.Trim().Equals(target, StringComparison.OrdinalIgnoreCase);
    }

    private FinishOutcome SelectWorld(AtkUnitBase* picker, string world)
    {
        var owner = Resolve(picker, 10);
        var list = owner == null ? null : owner->GetAsAtkComponentList();
        if (list == null || list->ListLength is <= 0 or > 256 || list->IsUpdatePending)
            return FinishOutcome.SelectingWorld;
#if !NET9_0
        if (list->IsScrollRefreshPending) return FinishOutcome.SelectingWorld;
#endif

        for (int index = 0; index < list->ListLength; index++)
        {
            var row = list->GetItemRenderer(index);
            if (row == null || row->ListItemIndex != index || row->OwnerNode == null ||
                !Visible(&row->OwnerNode->AtkResNode))
                continue;
            string? label = null;
            for (uint id = 7; id >= 5 && string.IsNullOrWhiteSpace(label); id--)
            {
                var caption = row->GetTextNodeById(id);
                if (caption != null && Visible(&caption->AtkResNode)) label = Text(caption);
            }
            if (!string.IsNullOrWhiteSpace(label)) readWorldRows.Add(index);
            if (!WorldMatches(label, world)) continue;
            if ((owner->NodeFlags & NodeFlags.Enabled) == 0) return FinishOutcome.SelectingWorld;
            if ((row->OwnerNode->NodeFlags & NodeFlags.Enabled) == 0 || list->GetItemDisabledState(index))
                return FinishOutcome.WorldUnavailable;
            if (!Ready) return FinishOutcome.SelectingWorld;
            // Confirm submits this list's SelectedItemIndex on both CN and Global.
            // Its hover preview and its last-clicked row can each differ from that index.
            if (list->SelectedItemIndex == index)
            {
                if (Registered(Resolve(picker, 13), AtkEventType.ButtonClick, (AtkEventListener*)picker) != null &&
                    Click(picker, 13))
                {
                    confirmedWorld = world;
                    Sent();
                }
            }
            else
            {
                var click = Registered(owner, AtkEventType.ListItemClick, (AtkEventListener*)picker);
                if (click != null && click->Param == 0)
                {
                    list->SelectItem(index, dispatchEvent: false);
                    if (list->SelectedItemIndex == index)
                    {
                        list->DispatchItemEvent(index, AtkEventType.ListItemClick);
                    }
                    Sent();
                }
            }
            return FinishOutcome.SelectingWorld;
        }
        int firstUnread = 0;
        while (firstUnread < list->ListLength && readWorldRows.Contains(firstUnread)) firstUnread++;
        if (firstUnread == list->ListLength) return FinishOutcome.WorldUnavailable;
        if (Ready)
        {
#if NET9_0
            list->SelectItem(firstUnread, dispatchEvent: false);
#else
            list->ScrollToItem((short)firstUnread);
#endif
            Sent();
        }
        return FinishOutcome.SelectingWorld;
    }

    private void EnterName(AtkUnitBase* editor, string name, CharacterNameStyle style)
    {
        if (string.IsNullOrWhiteSpace(name)) return;
        var parts = style == CharacterNameStyle.Global ? name.Split(' ') : [name];
        if (parts.Length != (style == CharacterNameStyle.Global ? 2 : 1)) return;
        // CN/TW only present one field. Read back the displayed text before confirming.
        for (int i = 0; i < parts.Length; i++)
        {
            uint id = style == CharacterNameStyle.Chinese && Resolve(editor, 7) == null ? 9u : (uint)(7 + 2 * i);
            var node = Resolve(editor, id);
            var input = node == null ? null : node->GetAsAtkComponentTextInput();
            if (input == null || (node->NodeFlags & NodeFlags.Enabled) == 0) return;
            if (ReadText(editor, id, 16) == parts[i]) continue;
            input->SetText(parts[i]);
            Sent(250);
            return;
        }
        if (Click(editor, 16))
        {
            handledNameRejection = false;
            confirmedName = name;
            Sent(1200);
        }
    }
}
