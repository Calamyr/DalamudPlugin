using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Component.GUI;
using static CharacterAutoCreate.NativeCreationUi;

namespace CharacterAutoCreate;

internal sealed unsafe partial class CreationLobby
{
    private CreationLobbyResult SelectWorld(AtkUnitBase* addon, CreationWorld target, long now)
    {
#if NET9_0
        // API 13 has no typed world-selector addon. Find its visible, name-matched row.
        var manager = &addon->UldManager;
        if (manager->NodeList == null || manager->NodeListCount > 4096)
            return WaitFor("world list to load");
        for (var i = 0; i < manager->NodeListCount; i++)
        {
            var owner = manager->NodeList[i];
            var list = owner == null ? null : owner->GetAsAtkComponentList();
            if (list == null || list->OwnerNode == null || !Visible(owner) ||
                (owner->NodeFlags & NodeFlags.Enabled) == 0 || list->ListLength is <= 0 or > 256)
                continue;
            for (var row = 0; row < list->ListLength; row++)
            {
                var renderer = list->GetItemRenderer(row);
                if (!MatchesWorld(renderer, row, target.Name))
                    continue;
                if (list->GetItemDisabledState(row))
                    return CreationLobbyResult.WorldUnavailable;
                if (ClickWorldRow(addon, list, renderer, row))
                    nextAction = now + 3500;
                return WaitFor("world selection to take effect");
            }
        }
#else
        var selector = (AddonCharaSelectWorldServer*)addon;
        var list = selector->WorldList;
        if (list == null || list->OwnerNode == null || !Visible(&list->OwnerNode->AtkResNode) ||
            (list->OwnerNode->NodeFlags & NodeFlags.Enabled) == 0 || list->ListLength is <= 0 or > 256 ||
            selector->WorldEntries.LongCount != list->ListLength)
            return WaitFor("world list to load");

        for (var row = 0; row < list->ListLength; row++)
        {
            ref var entry = ref selector->WorldEntries[row];
            if (entry.WorldId != target.Id)
                continue;
            if (!target.Name.Equals(WorldNameFromLabel(entry.DisplayName.ToString()), StringComparison.OrdinalIgnoreCase))
                return WaitFor("world entry name to match the target ID");
            if (list->GetItemDisabledState(row))
                return CreationLobbyResult.WorldUnavailable;

            if (!list->IsItemVisible(row, true))
            {
                if (list->PendingFirstVisibleItemIndex < 0 || list->PendingFirstVisibleItemIndex == list->FirstVisibleItemIndex)
                    list->ScrollToItem((short)row);
                return WaitFor("target world row to scroll into view");
            }

            var renderer = FindRenderer(list, row);
            if (!MatchesWorld(renderer, row, target.Name))
                return WaitFor("visible world row to match the target");
            // The global callback uses the lobby index. CN's shared list uses the bound renderer.
            if (naming.WorldSheetRegion == 1)
                Callback(addon, false, 25, 0, entry.Unk0);
            else if (!ClickWorldRow(addon, list, renderer, row))
                return WaitFor("world selection event");
            nextAction = now + 3500;
            return WaitFor("world selection to take effect");
        }
#endif
        return WaitFor("target world in the list");
    }

#if !NET9_0
    private uint? ReadWorldListCenter(AtkUnitBase* addon)
    {
        // When the selector covers the character menu its world label can disappear.
        var selector = (AddonCharaSelectWorldServer*)addon;
        var count = selector->WorldEntries.LongCount;
        if (selector->WorldList == null || count is <= 0 or > 256 || count != selector->WorldList->ListLength)
            return null;
        uint? center = null;
        for (var i = 0; i < count; i++)
        {
            ref var entry = ref selector->WorldEntries[i];
            if (worlds.Find(WorldNameFromLabel(entry.DisplayName.ToString())) is not { } world || world.Id != entry.WorldId ||
                center.HasValue && center != world.Center)
                return null;
            center = world.Center;
        }
        return center;
    }

    private static AtkComponentListItemRenderer* FindRenderer(AtkComponentList* list, int row)
    {
        // The virtualized CN list can bind the desired world to any visible renderer.
        if (list->ItemRendererList == null || list->AllocatedItemRendererListLength is <= 0 or > 4096)
            return null;
        for (var i = 0; i < list->AllocatedItemRendererListLength; i++)
        {
            var renderer = list->ItemRendererList[i].AtkComponentListItemRenderer;
            if (renderer != null && renderer->ListItemIndex == row && renderer->OwnerNode != null &&
                Visible(&renderer->OwnerNode->AtkResNode))
                return renderer;
        }
        return null;
    }
#endif

    private static bool MatchesWorld(AtkComponentListItemRenderer* renderer, int row, string name) =>
        renderer != null && renderer->ListItemIndex == row && renderer->OwnerNode != null &&
        Visible(&renderer->OwnerNode->AtkResNode) &&
        name.Equals(WorldNameFromLabel(Text(renderer->GetTextNodeById(2))), StringComparison.OrdinalIgnoreCase);

    private static bool ClickWorldRow(AtkUnitBase* addon, AtkComponentList* list, AtkComponentListItemRenderer* renderer, int row)
    {
        var node = list->OwnerNode;
        var evt = node->AtkEventManager.Event;
        for (var i = 0; evt != null && i < 128; i++, evt = evt->NextEvent)
        {
            if (evt->State.EventType != AtkEventType.ListItemClick || evt->Target != (AtkEventTarget*)node ||
                evt->Listener != (AtkEventListener*)addon)
                continue;
            AtkEventData data = default;
            data.ListItemData.ListItemRenderer = renderer;
            data.ListItemData.SelectedIndex = row;
            data.ListItemData.HoveredItemIndex3 = (short)row;
            addon->ReceiveEvent(AtkEventType.ListItemClick, (int)evt->Param, evt, &data);
            return true;
        }
        return false;
    }
}
