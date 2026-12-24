using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Lumina.Excel.Sheets;
using Lumina.Text.ReadOnly;
using static CharacterAutoCreate.NativeCreationUi;

namespace CharacterAutoCreate;

internal enum AppearanceResult { OtherScreen, Waiting, Acted, SlotUnavailable, SelectionUnavailable }

internal sealed unsafe partial class CreationAppearance(IGameGui gui, IDataManager data, ISeStringEvaluator evaluator)
{
    private readonly HashSet<string> dispatched = [];
    private int importedSlot;
    private int nextImportRow;
    private Regex? importPrompt;
    private string? birthdayLabel;
    private long nextBirthdayAction;

    internal void Reset()
    {
        dispatched.Clear();
        importedSlot = 0;
        nextImportRow = 0;
        importPrompt = null;
        birthdayLabel = null;
        nextBirthdayAction = 0;
        nextClassAction = 0;
    }

    internal AppearanceResult Tick(CharacterEntry entry, out string progressKey)
    {
        progressKey = "CreateCharacter";
        var yesno = Find(gui, "SelectYesno");
        if (yesno != null)
        {
            // Tick only runs after the lobby sent New Character for this row.
            if (importedSlot == 0 && !dispatched.Contains("selectImport") && Find(gui, "_CharaSelectListMenu") != null)
                return HasConfirmationCheckbox(yesno)
                    ? Once("loadAppearance", () => RespondYesno(yesno, 6))
                    : AppearanceResult.SlotUnavailable;
            if (Find(gui, "_CharaMakeFeature") != null)
            {
                progressKey = "SubmitAppearance";
                return Once("declineSave", () => RespondYesno(yesno, 1));
            }
            return AppearanceResult.OtherScreen;
        }
        if (Find(gui, "Dialogue") != null || Find(gui, "SelectOk") != null || Find(gui, "CharaMakeSelectYesNo") != null)
            return AppearanceResult.OtherScreen;

        var confirm = Find(gui, "CharaMakeDataImportDialog");
        if (confirm != null)
        {
            progressKey = "SelectAppearance";
            importPrompt ??= BuildImportPrompt(entry.AppearanceSlot);
            var prompt = ReadText(confirm, 2);
            if (string.IsNullOrWhiteSpace(prompt) || !importPrompt.IsMatch(Compact(prompt)))
                return AppearanceResult.Waiting;
            var result = Once("confirmImport", () => Click(confirm, 5));
            if (result == AppearanceResult.Acted) importedSlot = entry.AppearanceSlot;
            return result;
        }
        var import = Find(gui, "CharaMakeDataImport");
        if (import != null)
        {
            progressKey = "SelectAppearance";
            if (importedSlot == entry.AppearanceSlot) return AppearanceResult.Waiting;
            return SelectAppearance(import, entry.AppearanceSlot);
        }
        var feature = Find(gui, "_CharaMakeFeature");
        if (feature != null)
        {
            progressKey = "SubmitAppearance";
            return importedSlot == entry.AppearanceSlot && Resolve(feature, 37) != null
                ? Once("submitAppearance", () => Callback(feature, false, 100)) : AppearanceResult.Waiting;
        }
        var birthday = Find(gui, "_CharaMakeBirthDay");
        if (birthday != null)
        {
            progressKey = "SelectBirthday";
            return entry.Birthday is { } date ? SelectBirthday(birthday, date) : AppearanceResult.Waiting;
        }
        var guardian = Find(gui, "_CharaMakeGuardian");
        if (guardian != null)
        {
            progressKey = "SelectGuardian";
            return entry.Guardian is { } deity ? SelectGuardian(guardian, deity) : AppearanceResult.Waiting;
        }
        var classes = Find(gui, "_CharaMakeClassSelector");
        if (classes != null)
        {
            progressKey = "SelectClass";
            return entry.Class is { } job ? SelectClass(classes, job) : AppearanceResult.Waiting;
        }
        return AppearanceResult.OtherScreen;
    }

    private AppearanceResult Once(string action, Func<bool> dispatch)
    {
        if (dispatched.Contains(action) || !dispatch()) return AppearanceResult.Waiting;
        dispatched.Add(action);
        return AppearanceResult.Acted;
    }

    // The import dialog and slot labels can wrap localized sheet text onto multiple lines.
    private static string Compact(string text) => string.Concat(text.Where(c => !char.IsWhiteSpace(c)));

    private static bool Matches(string? actual, string expected) =>
        !string.IsNullOrWhiteSpace(actual) && Compact(actual) == Compact(expected);

    private Regex BuildImportPrompt(int slot)
    {
        var pattern = new StringBuilder("^");
        var foundSlot = false;
        foreach (var part in data.GetExcelSheet<Lobby>().GetRow(2164).Text)
        {
            if (part.Type == ReadOnlySePayloadType.Text)
                pattern.Append(Regex.Escape(Compact(part.ToString())));
            else if (part.ToString() == "<num(lnum2)>")
            {
                foundSlot = true;
                pattern.Append(slot.ToString(CultureInfo.InvariantCulture));
            }
            else
                pattern.Append(".*");
        }
        return new Regex(foundSlot ? pattern.Append('$').ToString() : "^$", RegexOptions.NonBacktracking);
    }

    private AppearanceResult SelectAppearance(AtkUnitBase* addon, int wantedSlot)
    {
        var owner = Resolve(addon, 7);
        var list = owner == null ? null : owner->GetAsAtkComponentList();
        if (list == null || list->IsUpdatePending || list->ListLength is < 0 or > 4096 ||
            (owner->NodeFlags & NodeFlags.Enabled) == 0 ||
            Registered(owner, AtkEventType.ListItemClick, (AtkEventListener*)addon) == null)
            return AppearanceResult.Waiting;
        if (dispatched.Contains("selectImport")) return AppearanceResult.Waiting;
        var label = evaluator.EvaluateFromLobby(2174, [wantedSlot]).ExtractText();
        // The list contains saved files only. Slot 8 can be the first row.
        while (nextImportRow < list->ListLength)
        {
            var index = nextImportRow;
            var row = list->GetItemRenderer(index);
            if (row == null || row->ListItemIndex != index || row->OwnerNode == null || !Visible(&row->OwnerNode->AtkResNode))
                return Once($"scrollImport{index}", () =>
                {
#if NET10_0_OR_GREATER
                    list->ScrollToItem((short)index);
#else
                    list->SelectItem(index, false);
#endif
                    return true;
                });
            var scope = &row->UldManager;
            if (scope->NodeList == null || scope->NodeListCount > 256) return AppearanceResult.Waiting;
            var hasText = false;
            for (var i = 0; i < scope->NodeListCount; i++)
            {
                var node = scope->NodeList[i];
                if (node == null || node->Type != NodeType.Text || !Visible(node)) continue;
                var caption = Text((AtkTextNode*)node);
                if (string.IsNullOrWhiteSpace(caption)) continue;
                hasText = true;
                if (!Matches(caption, label)) continue;
                if (list->GetItemDisabledState(index)) return AppearanceResult.SlotUnavailable;
                if (list->SelectedItemIndex != index)
                {
                    list->SelectItem(index, false);
                    if (Find(gui, "CharaMakeDataImport") != addon || Resolve(addon, 7) != owner ||
                        owner->GetAsAtkComponentList() != list || list->SelectedItemIndex != index) return AppearanceResult.Waiting;
                }
                list->DispatchItemEvent(index, AtkEventType.ListItemClick);
                dispatched.Add("selectImport");
                return AppearanceResult.Acted;
            }
            if (!hasText) return AppearanceResult.Waiting;
            nextImportRow++;
        }
        return AppearanceResult.SlotUnavailable;
    }
}
