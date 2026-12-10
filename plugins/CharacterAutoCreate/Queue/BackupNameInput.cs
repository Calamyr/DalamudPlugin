namespace CharacterAutoCreate;

internal static class BackupNameInput
{
    public static List<string> Parse(string input, ClientNaming naming)
    {
        var names = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using var reader = new StringReader(input.TrimStart('\uFEFF'));
        for (var lineNumber = 1; reader.ReadLine() is { } line; lineNumber++)
        {
            foreach (var group in line.Split([',', '，', ';', '；'], StringSplitOptions.RemoveEmptyEntries))
            {
                string? firstName = null;
                foreach (var cell in group.Split('\t', StringSplitOptions.RemoveEmptyEntries))
                {
                    var words = cell.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                    // A complete tab-separated cell must not supply the surname of an incomplete preceding cell.
                    if (firstName is not null && words.Length > 0 && words.Length % 2 == 0)
                        throw new QueueMessageException("NameSpace", lineNumber);

                    foreach (var word in words)
                    {
                        var name = word;
                        if (naming.Style == CharacterNameStyle.Global)
                        {
                            if (firstName is null)
                            {
                                firstName = word;
                                continue;
                            }
                            name = firstName + " " + word;
                            firstName = null;
                        }
                        naming.Validate(name, lineNumber);
                        if (seen.Add(name))
                            names.Add(name);
                    }
                }
                if (firstName is not null)
                    throw new QueueMessageException("NameSpace", lineNumber);
            }
        }
        return names;
    }
}
