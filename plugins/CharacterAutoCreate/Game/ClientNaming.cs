using Dalamud.Plugin.Services;

namespace CharacterAutoCreate;

internal sealed record ClientNaming(CharacterNameStyle? Style, byte WorldSheetRegion = 0)
{
    internal static ClientNaming Detect(IDataManager data)
    {
        // The installed ClassJob EXD pages identify the client even at the title screen.
        var china = data.FileExists("exd/classjob_0_chs.exd");
        var taiwan = data.FileExists("exd/classjob_0_tc.exd");
        var global = data.FileExists("exd/classjob_0_en.exd");
        return (china, taiwan, global) switch
        {
            (true, false, false) => new(CharacterNameStyle.Chinese, 2),
            (false, true, false) => new(CharacterNameStyle.Chinese, 4),
            (false, false, true) => new(CharacterNameStyle.Global, 1),
            _ => new(null, 0),
        };
    }

    internal void Validate(string name, int line) =>
        CharacterNameRules.Validate(name, Style ?? throw new QueueMessageException("UnknownClient"), line);
}
