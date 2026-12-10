using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Component.GUI;
using static CharacterAutoCreate.NativeCreationUi;

namespace CharacterAutoCreate;

internal sealed unsafe partial class CreationLobby
{
    private static bool TryReadRoster(AtkUnitBase* menu, uint world, int used, string requestedName,
        out IReadOnlySet<string>? existingHomeNames)
    {
        existingHomeNames = null;
        var lobby = AgentLobby.Instance();
        if (lobby == null || lobby->WorldId != world)
            return false;
        ref var data = ref lobby->LobbyData;
        ref var worlds = ref data.LobbyUIClient.CurrentDataCenterWorlds;
        var worldIndex = lobby->WorldIndex;
        if (worlds.LongCount is <= 0 or > 256 || worldIndex < 0 || worldIndex >= worlds.LongCount ||
            worlds[worldIndex].Id != world)
            return false;

        // Bind the game's roster to this world before reading its length. Subsequent slot
        // queries reuse that roster and apply the game's deletion and identity checks.
        var first = data.GetCharacterEntryByIndex(0, worldIndex, 0);
        var length = data.CharaSelectEntries.LongCount;
        if (length is < 0 or > 256)
            return false;
        var names = new List<string>((int)length);
        var homeNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var homeCount = 0;
        for (var slot = 0; slot < length; slot++)
        {
            var entry = slot == 0 ? first : data.GetCharacterEntryByIndex(0, worldIndex, slot);
            if (entry == null) continue;
            if (entry->ContentId == 0 || entry->HomeWorldId == 0 ||
                (entry->HomeWorldId != world && entry->CurrentWorldId != world))
                return false;
            var name = entry->NameString;
            if (string.IsNullOrWhiteSpace(name)) return false;
            names.Add(name);
            if (entry->HomeWorldId == world)
            {
                homeNames.Add(name);
                homeCount++;
            }
        }
        if (used != homeCount && used != names.Count)
            return false;

        var node = Resolve(menu, 12);
        var list = node == null ? null : node->GetAsAtkComponentList();
        if (list == null) return names.Count == 0;
        if (list->ListLength is < 0 or > 256 || list->IsUpdatePending) return false;
#if !NET9_0
        if (list->IsScrollRefreshPending) return false;
#endif
        // The login plugin reads up to eight visible slots. Match every displayed name to the
        // native roster without assuming its entries are sorted in the same order as the UI.
        var expected = Math.Min(8, names.Count);
        var matched = 0;
        for (var index = 0; index < Math.Min(8, list->ListLength); index++)
        {
            var row = list->GetItemRenderer(index);
            if (row == null || row->OwnerNode == null || !Visible(&row->OwnerNode->AtkResNode))
                continue;
            var slot = row->ListItemIndex;
            if (slot < 0 || slot >= list->ListLength ||
                row->OwnerNode->NodeId != (slot == 0 ? 2u : (uint)(21000 + slot))) continue;
            var caption = row->GetTextNodeById(6);
            var text = caption != null && Visible(&caption->AtkResNode) ? Text(caption)?.Trim() : null;
            if (string.IsNullOrEmpty(text)) continue;
            if (!names.Remove(text)) return false;
            matched++;
        }
        if (matched != expected) return false;
        if (homeNames.Contains(requestedName)) existingHomeNames = homeNames;
        return true;
    }
}
