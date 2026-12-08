using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Lumina.Text.ReadOnly;
using CharacterAutoLogin.Accounts;

namespace CharacterAutoLogin.GameData;

internal sealed unsafe partial class CharacterLobby(IGameGui gui, ISeStringEvaluator textEvaluator,
    Dalamud.Game.ClientLanguage clientLanguage) : ICharacterLobby
{
    private const string CharacterMenu = "_CharaSelectListMenu";
    private const string WorldMenu = "_CharaSelectWorldServer";

    public bool IsWorldListVisible => IsVisible(WorldMenu);
    public bool IsYesnoVisible => IsVisible("SelectYesno");
    public bool IsBlocked => IsVisible("SelectOk") || IsVisible("Dialogue") ||
                             IsVisible("_CharaMakeReturn") || IsVisible("_CharaMakeProgress") ||
                             IsVisible("CharaMakeDataImportDialog") || IsVisible("CharaMakeDataImport");

    private bool IsActionBlocked => IsYesnoVisible || IsBlocked;

    public string? ReadCurrentWorld()
    {
        var menu = Ready(CharacterMenu);
        return menu == null ? null : ReadText(menu->GetTextNodeById(8));
    }

    public string? ReadSelectedCharacter()
    {
        var info = Ready("_CharaSelectInfo");
        return info == null ? null : ReadText(info->GetTextNodeById(3));
    }

    public string? ReadCharacterName(int slot) => ReadCharacterName(Ready(CharacterMenu), slot, requireEnabled: false);

    private static string? ReadCharacterName(AtkUnitBase* menu, int slot, bool requireEnabled)
    {
        if (menu == null || slot is < 0 or > 7)
            return null;

        var node = menu->GetNodeById(12);
        var list = Visible(node) ? node->GetAsAtkComponentList() : null;
        if (list == null || slot >= list->ListLength ||
            (requireEnabled && ((node->NodeFlags & NodeFlags.Enabled) == 0 || list->GetItemDisabledState(slot))))
            return null;

        // Scan the existing renderers without renumbering absent slots.
        var rendererId = slot == 0 ? 2u : (uint)(21000 + slot);
        for (var index = 0; index < Math.Min(8, list->ListLength); index++)
        {
            var row = list->GetItemRenderer(index);
            if (row != null && row->ListItemIndex == slot && row->OwnerNode != null &&
                row->OwnerNode->NodeId == rendererId && Visible(&row->OwnerNode->AtkResNode))
                return ReadText(row->GetTextNodeById(6));
        }
        return null;
    }

    public bool TryOpenWorldList()
    {
        var menu = Ready(CharacterMenu);
        if (menu == null || IsActionBlocked || IsWorldListVisible)
            return false;

        return ActivateWorldListButton(menu, menu->GetNodeById(4), 36);
    }

    public bool TryCloseWorldList()
    {
        var menu = Ready(WorldMenu);
        if (menu == null || IsActionBlocked)
            return false;

        var window = menu->GetComponentByNodeId(8);
        return window != null && ActivateWorldListButton(menu, window->GetNodeById(7), 37);
    }

    private static bool ActivateWorldListButton(AtkUnitBase* menu, AtkResNode* node, int globalCommand)
    {
        var region = ClientRegion.Read();
        if (region == GameRegion.China)
            return ClickRegisteredButton(menu, node);
        if (region != GameRegion.Global || !EnabledButton(node))
            return false;

        Fire(menu, [globalCommand]);
        return true;
    }

    public WorldSelectionResult TrySelectWorld(GameRegion region, uint worldId, string world)
    {
        var menu = Ready(WorldMenu);
        if (menu == null || IsActionBlocked || worldId == 0 || string.IsNullOrWhiteSpace(world) ||
            ClientRegion.Read() != region)
            return WorldSelectionResult.None;

        var worlds = (AddonCharaSelectWorldServer*)menu;
        var list = worlds->WorldList;
        if (list == null || list->OwnerNode == null)
            return WorldSelectionResult.None;

        // The shared CN world list and the international list have different owning nodes.
        var listNodeId = list->OwnerNode->NodeId;
        if (EnabledList(menu, listNodeId) != list || list->ListLength is <= 0 or > 256 ||
            worlds->WorldEntries.LongCount != list->ListLength)
            return WorldSelectionResult.None;

        for (var row = 0; row < list->ListLength; row++)
        {
            ref var entry = ref worlds->WorldEntries[row];
            if (entry.WorldId != worldId || !world.Equals(entry.DisplayName.ToString(), StringComparison.OrdinalIgnoreCase))
                continue;

            if (region == GameRegion.China && !list->IsItemVisible(row, true))
            {
                // The next game update applies the pending scroll and rebinds the visible renderers.
                if (list->PendingFirstVisibleItemIndex >= 0 && list->PendingFirstVisibleItemIndex != list->FirstVisibleItemIndex)
                    return WorldSelectionResult.None;

                list->ScrollToItem((short)row);
                return WorldSelectionResult.Scrolled;
            }

            if (list->GetItemDisabledState(row))
                return WorldSelectionResult.None;
            var renderer = region == GameRegion.China ? FindWorldRenderer(list, row) : list->GetItemRenderer(row);
            if (renderer == null || renderer->ListItemIndex != row || renderer->OwnerNode == null ||
                !Visible(&renderer->OwnerNode->AtkResNode) ||
                !world.Equals(ReadText(renderer->GetTextNodeById(2)), StringComparison.OrdinalIgnoreCase))
                return WorldSelectionResult.None;

            if (region == GameRegion.China)
                return ClickWorldRow(menu, list, renderer, row) ? WorldSelectionResult.Selected : WorldSelectionResult.None;

            // The international callback uses the entry's lobby index, not its display position.
            Fire(menu, [25, 0, entry.Unk0]);
            return WorldSelectionResult.Selected;
        }

        return WorldSelectionResult.None;
    }

    private static AtkComponentListItemRenderer* FindWorldRenderer(AtkComponentList* list, int index)
    {
        // Long lists reuse renderers. A renderer's bound ListItemIndex identifies its current world.
        if (list->ItemRendererList == null || list->AllocatedItemRendererListLength is <= 0 or > 4096)
            return null;
        for (var i = 0; i < list->AllocatedItemRendererListLength; i++)
        {
            var renderer = list->ItemRendererList[i].AtkComponentListItemRenderer;
            if (renderer != null && renderer->ListItemIndex == index && renderer->OwnerNode != null && Visible(&renderer->OwnerNode->AtkResNode))
                return renderer;
        }
        return null;
    }

    private static bool ClickWorldRow(AtkUnitBase* menu, AtkComponentList* list, AtkComponentListItemRenderer* renderer, int index)
    {
        var owner = list->OwnerNode;
        if (owner == null)
            return false;
        var evt = owner->AtkEventManager.Event;
        for (var i = 0; evt != null && i < 128; i++, evt = evt->NextEvent)
        {
            if (evt->State.EventType != AtkEventType.ListItemClick || evt->Param != 0 || evt->Listener != (AtkEventListener*)menu)
                continue;

            AtkEventData data = default;
            data.ListItemData.ListItemRenderer = renderer;
            data.ListItemData.SelectedIndex = index;
            data.ListItemData.HoveredItemIndex3 = (short)index;
            menu->ReceiveEvent(AtkEventType.ListItemClick, 0, evt, &data);
            return true;
        }
        return false;
    }

    public bool TrySelectCharacter(string world, int slot)
    {
        var menu = Ready(CharacterMenu);
        if (menu == null || IsActionBlocked || IsWorldListVisible ||
            string.IsNullOrWhiteSpace(world) || !world.Equals(ReadText(menu->GetTextNodeById(8)), StringComparison.OrdinalIgnoreCase))
            return false;

        if (ReadCharacterName(menu, slot, requireEnabled: true) == null)
            return false;

        Fire(menu, [29, 0, slot]);
        return true;
    }

    public bool TryReturnToTitle()
    {
        var menu = Ready("_CharaSelectReturn");
        return menu != null && !IsActionBlocked && !IsWorldListVisible && ClickRegisteredButton(menu, menu->GetNodeById(4), 0u);
    }

    private static bool ClickRegisteredButton(AtkUnitBase* menu, AtkResNode* node, uint? parameter = null)
    {
        if (menu == null || !EnabledButton(node) || !node->IsEventRegistered(AtkEventType.ButtonClick) ||
            (parameter.HasValue && node->GetEventParam(AtkEventType.ButtonClick) != parameter.Value))
            return false;

        AtkEventDispatcher.Event click = default;
        click.State.EventType = AtkEventType.ButtonClick;
        node->DispatchEvent(&click);
        return true;
    }

    private bool IsVisible(string name)
    {
        var addon = gui.GetAddonByName(name);
        return !addon.IsNull && addon.IsVisible;
    }

    private AtkUnitBase* Ready(string name)
    {
        var addon = gui.GetAddonByName(name);
        return !addon.IsNull && addon.IsReady && addon.IsVisible ? (AtkUnitBase*)addon.Address : null;
    }

    private static AtkComponentList* EnabledList(AtkUnitBase* menu, uint id)
    {
        var node = menu->GetNodeById(id);
        return Visible(node) && (node->NodeFlags & NodeFlags.Enabled) != 0 ? node->GetAsAtkComponentList() : null;
    }

    private static bool EnabledButton(AtkResNode* node)
    {
        var button = node == null ? null : node->GetAsAtkComponentButton();
        return button != null && Visible(node) && button->IsEnabled;
    }

    private static string? ReadText(AtkTextNode* node)
    {
        if (node == null || !Visible(&node->AtkResNode))
            return null;

        ref var value = ref node->NodeText;
        if (value.StringPtr.Value == null || value.BufUsed < 1 || value.BufUsed > value.BufSize)
            return null;
        var text = new ReadOnlySeStringSpan(value.AsSpan()).ExtractText().Trim();
        return text.Length > 0 ? text : null;
    }

    private static bool Visible(AtkResNode* node)
    {
        for (var depth = 0; node != null && depth < 64; depth++, node = node->ParentNode)
        {
            if (!node->IsVisible()) return false;
            if (node->ParentNode == null) return true;
        }
        return false;
    }

    private static void Fire(AtkUnitBase* menu, ReadOnlySpan<int> arguments)
    {
        AtkValue* values = stackalloc AtkValue[arguments.Length];
        for (var i = 0; i < arguments.Length; i++)
            values[i] = new AtkValue { Type = AtkValueType.Int, Int = arguments[i] };
        menu->FireCallback((uint)arguments.Length, values, false);
    }
}
