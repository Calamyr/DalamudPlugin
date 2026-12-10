using Dalamud.Plugin.Services;
using Lumina;
using Lumina.Data;
using Lumina.Excel.Exceptions;
using Lumina.Excel.Sheets;

namespace CharacterAutoCreate;

internal readonly record struct CreationWorld(uint Id, uint Center, string Name);

internal sealed class GameWorlds(IDataManager data, ClientNaming naming)
{
    private IReadOnlyList<string>? names;
    private Dictionary<string, CreationWorld>? catalog;

    private Dictionary<string, CreationWorld> Catalog => catalog ??= LoadWorlds(data.GameData, naming.WorldSheetRegion);

    internal IReadOnlyList<string> GetNames() => names ??= Catalog.Keys.Order(StringComparer.Ordinal).ToArray();

    internal CreationWorld? Find(string? name) =>
        name != null && Catalog.TryGetValue(name.Trim(), out var world) ? world : null;

    internal uint? FindCreationDataCenter(string worldName)
    {
        if (Find(worldName) is not { } world) return null;
        if (naming.WorldSheetRegion != 2) return world.Center;

        // CN's World sheet assigns all worlds to the same lobby. The official World Visit
        // list gives their logical memberships; the group IDs come from WorldDCGroupType.
        return world.Id switch
        {
            1042 or 1044 or 1081 or 1060 or 1167 or 1173 or 1174 or 1175 => 101, // 陆行鸟
            1170 or 1171 or 1172 or 1076 or 1113 or 1121 or 1166 or 1176 => 102, // 莫古力
            1043 or 1169 or 1106 or 1045 or 1177 or 1178 or 1179 => 103,         // 猫小胖
            1192 or 1183 or 1180 or 1186 or 1201 => 104,                       // 豆豆柴
            _ => null,
        };
    }

    private static Dictionary<string, CreationWorld> LoadWorlds(GameData game, byte region)
    {
        var result = new Dictionary<string, CreationWorld>(StringComparer.OrdinalIgnoreCase);
        try
        {
            // The regional spelling is stored in the language-neutral World sheet.
            if (region == 0 || game.GetExcelSheet<World>(Language.None) is not { } worlds)
                return result;

            foreach (var world in worlds)
            {
                if (world.Region != region || !IsPlayerWorld(world))
                    continue;
                var name = world.Name.ExtractText().Trim();
                var center = world.DataCenter.RowId;
#if !NET9_0
                // Global JP worlds share a physical center but use different logical lobby groups.
                if (region == 1 && world.Unknown0 != 0)
                    center = world.Unknown0;
#endif
                if (name.Length > 0)
                    result.TryAdd(name, new CreationWorld(world.RowId, center, name));
            }
            return result;
        }
        catch (Exception ex) when (ex is SheetNotFoundException or MismatchedColumnHashException
                                     or UnsupportedLanguageException or IOException or InvalidDataException)
        {
            return [];
        }
    }

    private static bool IsPlayerWorld(World world)
    {
        if (world.DataCenter.RowId == 0)
            return false;

        // CN and TW player worlds have IsPublic=false. Lower IDs also include
        // lobby and test servers even when those rows have a data center.
        return world.Region switch
        {
            1 => world.IsPublic && world.DataCenter.ValueNullable is { IsCloud: false },
            2 => world.RowId >= 1000,
            4 => world.RowId >= 4028,
            _ => false,
        };
    }
}
