using System.Globalization;

namespace CharacterAutoCreate;

internal readonly record struct CharacterBirthday(int Month, int Day)
{
    public static bool TryParse(string text, out CharacterBirthday birthday)
    {
        birthday = default;
        var parts = text.Split('/', StringSplitOptions.TrimEntries);
        if (parts.Length != 2 ||
            !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var month) || month is < 1 or > 12 ||
            !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var day) || day is < 1 or > 32)
            return false;

        birthday = new(month, day);
        return true;
    }

    public override string ToString() => FormattableString.Invariant($"{Month}/{Day}");
}
