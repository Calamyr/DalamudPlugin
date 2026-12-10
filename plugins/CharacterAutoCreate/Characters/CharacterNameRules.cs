using System.Text;

namespace CharacterAutoCreate;

internal enum CharacterNameStyle { Global, Chinese }

internal static class CharacterNameRules
{
    internal static void Validate(string name, CharacterNameStyle style, int lineNumber)
    {
        if (string.IsNullOrEmpty(name))
            throw new QueueMessageException("NameRequired", lineNumber);

        if (style == CharacterNameStyle.Chinese)
        {
            var length = 0;
            foreach (var rune in name.EnumerateRunes())
            {
                if (++length > 6)
                    throw new QueueMessageException("ChineseLength", lineNumber);
                if (!(rune.IsAscii && char.IsAsciiLetter((char)rune.Value)) && !IsHanIdeograph(rune.Value))
                    throw new QueueMessageException("ChineseLetters", lineNumber);
            }
            return;
        }

        var space = name.IndexOf(' ');
        if (space <= 0 || space == name.Length - 1 || space != name.LastIndexOf(' '))
            throw new QueueMessageException("NameSpace", lineNumber);

        ValidatePart(name.AsSpan(0, space), lineNumber);
        ValidatePart(name.AsSpan(space + 1), lineNumber);
        if (name.Length - 1 > 20)
            throw new QueueMessageException("CombinedLength", lineNumber);
    }

    private static void ValidatePart(ReadOnlySpan<char> part, int lineNumber)
    {
        if (part.Length is < 2 or > 15)
            throw new QueueMessageException("PartLength", lineNumber);
        if (!char.IsAsciiLetter(part[0]))
            throw new QueueMessageException("FirstLetter", lineNumber);

        foreach (var c in part)
            if (!char.IsAsciiLetter(c) && c is not ('-' or '\''))
                throw new QueueMessageException("NameLetters", lineNumber);

        if (part.Contains("--", StringComparison.Ordinal) || part.Contains("-'", StringComparison.Ordinal) ||
            part.Contains("'-", StringComparison.Ordinal))
            throw new QueueMessageException("Hyphen", lineNumber);
    }

    // Assigned CJK unified and compatibility ideographs, including the ideographic zero.
    // Unicode 17.0, https://www.unicode.org/Public/17.0.0/ucd/PropList.txt
    private static bool IsHanIdeograph(int scalar) => scalar is
        0x3007 or >= 0x3400 and <= 0x4DBF or >= 0x4E00 and <= 0x9FFF or
        >= 0xF900 and <= 0xFA6D or >= 0xFA70 and <= 0xFAD9 or
        >= 0x20000 and <= 0x2A6DF or >= 0x2A700 and <= 0x2B81D or
        >= 0x2B820 and <= 0x2CEAD or >= 0x2CEB0 and <= 0x2EBE0 or
        >= 0x2EBF0 and <= 0x2EE5D or >= 0x2F800 and <= 0x2FA1D or
        >= 0x30000 and <= 0x3134A or >= 0x31350 and <= 0x33479;
}
