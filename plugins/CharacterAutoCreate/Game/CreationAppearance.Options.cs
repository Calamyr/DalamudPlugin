using System.Security.Cryptography;
using System.Text;
using FFXIVClientStructs.FFXIV.Component.GUI;
using static CharacterAutoCreate.NativeCreationUi;

namespace CharacterAutoCreate;

internal sealed unsafe partial class CreationAppearance
{
    private static readonly Task<bool> SelectionLayoutVerified = Task.Run(HasKnownSelectionLayout);
    private long nextClassAction;

    private AppearanceResult SelectBirthday(AtkUnitBase* addon, CharacterBirthday target)
    {
        var now = Environment.TickCount64;
        if (now < nextBirthdayAction) return AppearanceResult.Waiting;

        // Node 37 is the in-game nameday. The converted date on node 38 can be
        // identical for different days (e.g. both 4/7 and 4/8 display as 4/7).
        var selected = ReadText(addon, 37);
        if (string.IsNullOrWhiteSpace(selected)) return AppearanceResult.Waiting;
        var owner = Resolve(addon, 3);
        var dropdown = owner == null ? null : owner->GetAsAtkComponentDropdownList();
        if (dropdown == null || dropdown->OpenStateChangePending || dropdown->List == null ||
            dropdown->List->ListLength != 12) return AppearanceResult.Waiting;

        birthdayLabel ??= NormalizeDate(evaluator.EvaluateFromLobby(37, [target.Month, target.Day], data.Language).ExtractText());
        if (birthdayLabel.Length == 0) return AppearanceResult.SelectionUnavailable;

        var monthIndex = target.Month - 1;
        bool sent;
        if (dropdown->List->SelectedItemIndex != monthIndex)
            sent = dropdown->IsOpen ? SelectMonth(addon, dropdown, monthIndex) : ToggleMonth(addon, dropdown, true);
        else if (dropdown->IsOpen)
            sent = ToggleMonth(addon, dropdown, false);
        else if (NormalizeDate(selected) != birthdayLabel)
            sent = Click(addon, (uint)(target.Day + 4));
        else
            sent = Click(addon, 39);

        // Recheck the selection after the UI settles. A dispatched event alone
        // must neither block another attempt nor reset the queue timeout.
        if (sent) nextBirthdayAction = now + 1000;
        return AppearanceResult.Waiting;
    }

    private static string NormalizeDate(string date) => Compact(date.Normalize(NormalizationForm.FormKC));

    private static bool ToggleMonth(AtkUnitBase* addon, AtkComponentDropDownList* dropdown, bool open)
    {
        if (dropdown->IsOpen == open)
            return false;
        var node = Resolve(addon, 3, 2);
        var checkbox = node == null ? null : node->GetAsAtkComponentCheckBox();
        if (checkbox == null || checkbox != dropdown->Checkbox || !checkbox->IsEnabled) return false;
        var evt = Registered(node, AtkEventType.ButtonClick, (AtkEventListener*)dropdown);
        if (evt == null) return false;
        var click = *evt;
        checkbox->SetChecked(open);
        AtkEventData eventData = default;
        ((AtkEventListener*)dropdown)->ReceiveEvent(AtkEventType.ButtonClick, (int)click.Param, &click, &eventData);
        return true;
    }

    private bool SelectMonth(AtkUnitBase* addon, AtkComponentDropDownList* dropdown, int index)
    {
        var owner = Resolve(addon, 3, 3);
        var list = owner == null ? null : owner->GetAsAtkComponentList();
        if (list == null || list != dropdown->List || list->ListLength != 12 || index is < 0 or >= 12 ||
            (owner->NodeFlags & NodeFlags.Enabled) == 0 || list->GetItemDisabledState(index) ||
            !owner->IsEventRegistered(AtkEventType.ListItemClick) ||
            Registered(owner, AtkEventType.ListItemHighlight, (AtkEventListener*)addon) == null) return false;
        var row = list->GetItemRenderer(index);
        if (row == null || row->ListItemIndex != index || row->OwnerNode == null || !Visible(&row->OwnerNode->AtkResNode))
            return false;
        dropdown->SelectItem(index);
        if (list->SelectedItemIndex != index) return false;
        list->DispatchItemEvent(index, AtkEventType.ListItemHighlight);
        var current = Find(gui, "_CharaMakeBirthDay");
        if (current != addon || Resolve(current, 3, 3) != owner || owner->GetAsAtkComponentList() != list ||
            !dropdown->IsOpen || dropdown->OpenStateChangePending || list->SelectedItemIndex != index) return true;
        list->DispatchItemEvent(index, AtkEventType.ListItemClick);
        return true;
    }

    private AppearanceResult SelectGuardian(AtkUnitBase* addon, GuardianDeity deity)
    {
        if (!SelectionLayoutVerified.IsCompleted) return AppearanceResult.Waiting;
        if (!SelectionLayoutVerified.IsCompletedSuccessfully || !SelectionLayoutVerified.Result || !Enum.IsDefined(deity))
            return AppearanceResult.SelectionUnavailable;

        var index = (int)deity - 1;
        var node = Resolve(addon, (uint)(4 + index));
        var radio = node == null ? null : node->GetAsAtkComponentRadioButton();
        var evt = Registered(node, AtkEventType.ButtonClick, (AtkEventListener*)addon);
        if (radio == null || !radio->IsEnabled || evt == null || evt->Param != (uint)(2 + index))
            return AppearanceResult.Waiting;

        // In both verified clients the guardian's ButtonClick handler stores (param - 2)
        // at 0x248. Confirm reads that same field. Hover and SetActive do not commit it.
        const int committedGuardianOffset = 0x248;
        int committed = *(int*)((byte*)addon + committedGuardianOffset);
        if (committed == index && radio->IsSelected)
        {
            var confirm = Registered(Resolve(addon, 17), AtkEventType.ButtonClick, (AtkEventListener*)addon);
            if (confirm == null || confirm->Param != 0) return AppearanceResult.Waiting;
            return Once("confirmGuardian", () => Click(addon, 17));
        }

        return Once("selectGuardian", () =>
        {
            var click = *evt;
            if (!radio->IsSelected)
            {
#if NET10_0_OR_GREATER
                radio->SetActive();
#else
                radio->SetChecked(true);
#endif
            }
            AtkEventData eventData = default;
            addon->ReceiveEvent(AtkEventType.ButtonClick, (int)click.Param, &click, &eventData);
            return true;
        });
    }

    private AppearanceResult SelectClass(AtkUnitBase* addon, StartingClass job)
    {
        if (!SelectionLayoutVerified.IsCompleted) return AppearanceResult.Waiting;
        if (!SelectionLayoutVerified.IsCompletedSuccessfully || !SelectionLayoutVerified.Result)
            return AppearanceResult.SelectionUnavailable;

        // The class tree's indices include children of collapsed groups.
        var index = job switch
        {
            StartingClass.Gladiator => 1,
            StartingClass.Marauder => 2,
            StartingClass.Conjurer => 4,
            StartingClass.Pugilist => 6,
            StartingClass.Lancer => 7,
            StartingClass.Archer => 8,
            StartingClass.Thaumaturge => 9,
            StartingClass.Arcanist => 10,
            _ => -1,
        };
        var now = Environment.TickCount64;
        if (index < 0 || now < nextClassAction) return AppearanceResult.Waiting;
        var node = Resolve(addon, 6);
        var tree = node == null ? null : node->GetAsAtkComponentTreeList();
        if (tree == null || tree->LayoutRefreshPending || tree->Items.Count <= index ||
            (node->NodeFlags & NodeFlags.Enabled) == 0) return AppearanceResult.Waiting;
        var item = tree->Items[index].Value;
        if (item == null || item->Depth == 0 || item->StringValues.Count == 0 || item->UIntValues.Count < 2)
            return AppearanceResult.Waiting;
        // These two client builds store a signed creation code from the leaf in the selector's
        // click handler. Rollover and tree highlighting do not write this field.
        uint wantedCode = item->UIntValues[1];
        uint classCode = job == StartingClass.Arcanist ? 7u : (uint)job - 1;
        if (wantedCode != classCode) return AppearanceResult.SelectionUnavailable;
        const int committedClassOffset = 0x250;
        int committedCode = *(int*)((byte*)addon + committedClassOffset);
        if (committedCode == (int)wantedCode)
        {
            if (Click(addon, 7)) nextClassAction = now + 1500;
            return AppearanceResult.Waiting;
        }
        if (item->IsHidden)
        {
            var group = tree->FindItemGroup(item);
            if (group == null || group->Depth != 0) return AppearanceResult.Waiting;
            dispatched.Remove("previewClass");
            tree->ExpandGroupExclusively(group, false);
            tree->LayoutRefreshPending = true;
            nextClassAction = now + 400;
            return AppearanceResult.Waiting;
        }

        // Hidden siblings can share a renderer. A bound class row carries the full tree index.
        var row = item->Renderer;
        if (row == null || row->OwnerNode == null || !row->IsEnabled || row->ListItemIndex != index ||
            !Visible(&row->OwnerNode->AtkResNode)) return AppearanceResult.Waiting;
        var caption = row->GetTextNodeById(2);
        if (caption == null || !Visible(&caption->AtkResNode) || Text(caption) != item->StringValues[0].ToString())
            return AppearanceResult.Waiting;

        if (tree->SelectedItemIndex != index)
        {
            dispatched.Remove("previewClass");
            tree->SelectItem(index, false);
            nextClassAction = now + 400;
            return AppearanceResult.Waiting;
        }

        // The class selector previews on rollover and commits on click. Its receiver reads the
        // tree item as well as the renderer. A generic list click only supplies the renderer.
        bool preview = !dispatched.Contains("previewClass");
        var type = preview ? AtkEventType.ListItemRollOver : AtkEventType.ListItemClick;
        var evt = Registered(node, type, (AtkEventListener*)addon);
        if (evt == null) return AppearanceResult.Waiting;
        AtkEventData eventData = default;
        eventData.ListItemData.ListItemRenderer = row;
        eventData.ListItemData.ListItem = item;
        eventData.ListItemData.SelectedIndex = index;
        eventData.ListItemData.HoveredItemIndex3 = (short)index;
        addon->ReceiveEvent(type, (int)evt->Param, evt, &eventData);
        if (preview) dispatched.Add("previewClass");
        // On the next tick compare the committed field again before confirming or retrying the click.
        nextClassAction = now + 700;
        return AppearanceResult.Waiting;
    }

    private static bool HasKnownSelectionLayout()
    {
        var path = Environment.ProcessPath;
        if (path == null || !string.Equals(Path.GetFileName(path), "ffxiv_dx11.exe", StringComparison.OrdinalIgnoreCase))
            return false;
        try
        {
            using var image = File.OpenRead(path);
            // Global and mainland China 2026.11.25.0000.0000 have different binaries.
            return Convert.ToHexString(SHA256.HashData(image)) is
                "7CD1FED8AC63EEF70C9E1B0F112527D05CEAE39A5DAD747FE1112C98A44E9BE6" or
                "15A24E8E26491B0CD0CB210897B8CC3540B786CF9D982E4102F6681FEFDB3FB4";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
