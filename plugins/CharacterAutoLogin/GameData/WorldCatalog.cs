using Dalamud.Plugin.Services;
using Lumina.Data;
using Lumina.Excel.Exceptions;
using Lumina.Excel.Sheets;
using CharacterAutoLogin.Accounts;

namespace CharacterAutoLogin.GameData;

internal abstract record CatalogOption(uint Id, string Name);
internal sealed record WorldOption(uint Id, string Name) : CatalogOption(Id, Name);
internal sealed record CenterOption(uint Id, string Name, WorldOption[] Worlds) : CatalogOption(Id, Name);

internal sealed class WorldCatalog(IDataManager data)
{
    // CN's shared lobby groups all active worlds together. These IDs group the settings UI only.
    private static readonly (uint Id, string Name, uint[] WorldIds)[] ChineseWorldGroups =
    [
        (50, "陆行鸟", [1042, 1044, 1081, 1060, 1167, 1173, 1174, 1175]),
        (51, "莫古力", [1170, 1171, 1172, 1076, 1113, 1121, 1166, 1176]),
        (52, "猫小胖", [1043, 1169, 1106, 1045, 1177, 1178, 1179]),
        (53, "豆豆柴", [1192, 1183, 1180, 1186, 1201]),
    ];

    private readonly Dictionary<GameRegion, CenterOption[]> cache = [];
    private readonly Dictionary<(GameRegion, uint), CenterOption> centersById = [];
    private readonly Dictionary<(GameRegion, uint Center, uint World), string> worldNames = [];
    private readonly Dictionary<string, uint> globalCenters = new(StringComparer.OrdinalIgnoreCase);

    public uint? FindGlobalCenter(string world)
    {
        For(GameRegion.Global);
        return globalCenters.TryGetValue(world, out var center) ? center : null;
    }

    public CenterOption? FindCenter(GameRegion region, uint id)
    {
        For(region);
        return centersById.GetValueOrDefault((region, id));
    }

    public string? FindWorld(GameRegion region, uint center, uint world)
    {
        if (center == 0 || world == 0)
            return null;

        For(region);
        return worldNames.GetValueOrDefault((region, center, world));
    }

    public CenterOption[] For(GameRegion region)
    {
        if (cache.TryGetValue(region, out var known))
            return known;

        CenterOption[] result;
        try
        {
            result = region == GameRegion.China ? ReadChineseCenters() : ReadGlobalCenters();
        }
        catch (Exception ex) when (ex is SheetNotFoundException or MismatchedColumnHashException or UnsupportedLanguageException)
        {
            result = [];
        }

        foreach (var center in result)
        {
            centersById[(region, center.Id)] = center;
            foreach (var world in center.Worlds)
            {
                worldNames[(region, center.Id, world.Id)] = world.Name;
                if (region == GameRegion.Global)
                    globalCenters[world.Name] = center.Id;
            }
        }
        cache[region] = result;
        return result;
    }

    private CenterOption[] ReadChineseCenters()
    {
        var worlds = data.GameData.GetExcelSheet<World>(Language.ChineseSimplified);
        if (worlds is null)
            return [];

        return ChineseWorldGroups.Select(group =>
        {
            var options = new List<WorldOption>(group.WorldIds.Length);
            foreach (var id in group.WorldIds)
                if (worlds.TryGetRow(id, out var row))
                    options.Add(new WorldOption(id, row.Name.ExtractText()));
            return new CenterOption(group.Id, group.Name, options.ToArray());
        }).ToArray();
    }

    private CenterOption[] ReadGlobalCenters()
    {
        var centers = data.GetExcelSheet<WorldDCGroupType>();
        return data.GetExcelSheet<World>()
            .Where(row => row.IsPublic)
            .GroupBy(row => row.Unknown0 == 0 ? row.DataCenter.RowId : row.Unknown0)
            .Where(group => group.Key is >= 1 and <= 11)
            .Select(group => new CenterOption(group.Key, centers.GetRow(group.Key).Name.ExtractText(),
                group.Select(row => new WorldOption(row.RowId, row.Name.ExtractText()))
                    .OrderBy(world => world.Name, StringComparer.CurrentCulture).ToArray()))
            .OrderBy(center => center.Name, StringComparer.CurrentCulture).ToArray();
    }
}
