using System.Globalization;

namespace CharacterAutoCreate;

internal static class QueueImport
{
    public static List<CharacterEntry> Parse(string text, IReadOnlyList<CharacterEntry> existing, ClientNaming naming)
    {
        var namesByWorld = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        bool AddName(string world, string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return true;
            if (!namesByWorld.TryGetValue(world, out var names))
            {
                names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                namesByWorld.Add(world, names);
            }
            return names.Add(name);
        }

        foreach (var entry in existing)
            AddName(entry.World.Trim(), entry.Name.Trim());

        var entries = new List<CharacterEntry>();
        using var reader = new StringReader(text.TrimStart('\uFEFF'));
        for (var lineNumber = 1; reader.ReadLine() is { } line; lineNumber++)
        {
            if (string.IsNullOrWhiteSpace(line))
                continue;

            var fields = line.Split([',', '，'], StringSplitOptions.TrimEntries);
            if (fields.Length != 6)
                throw new QueueMessageException("ColumnCount", lineNumber, fields.Length);

            int.TryParse(fields[3], NumberStyles.None, CultureInfo.InvariantCulture, out var slot);
            var entry = new CharacterEntry
            {
                Name = fields[0],
                World = fields[1],
                Class = StartingClasses.TryParse(fields[2], out var startingClass) ? startingClass : null,
                AppearanceSlot = slot,
                Birthday = CharacterBirthday.TryParse(fields[4], out var birthday) ? birthday : null,
                Guardian = GuardianDeities.TryParse(fields[5], out var guardian) ? guardian : null,
            };
            Validate(entry, naming, lineNumber);
            if (!AddName(entry.World, entry.Name))
                throw new QueueMessageException("DuplicateName", lineNumber);
            entries.Add(entry);
        }

        if (entries.Count == 0)
            throw new QueueMessageException("NothingToImport");
        return entries;
    }

    internal static void ValidateManual(CharacterEntry entry, IReadOnlyList<CharacterEntry> existing, ClientNaming naming)
    {
        Validate(entry, naming, 1, "ManualNameWorldRequired");
        if (!string.IsNullOrWhiteSpace(entry.Name) && existing.Any(row =>
            string.Equals(row.World.Trim(), entry.World, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(row.Name.Trim(), entry.Name, StringComparison.OrdinalIgnoreCase)))
            throw new QueueMessageException("ManualDuplicate");
    }

    internal static void Validate(CharacterEntry entry, ClientNaming naming, int line, string requiredFieldsKey = "NameWorldRequired")
    {
        if (string.IsNullOrWhiteSpace(entry.World))
            throw new QueueMessageException(requiredFieldsKey, line);
        if (!string.IsNullOrWhiteSpace(entry.Name))
            naming.Validate(entry.Name, line);
        if (entry.Class is not { } job || !Enum.IsDefined(job))
            throw new QueueMessageException("InvalidClass", line);
        if (entry.AppearanceSlot < 1)
            throw new QueueMessageException("InvalidSlot", line);
        if (entry.Birthday is not { Month: >= 1 and <= 12, Day: >= 1 and <= 32 })
            throw new QueueMessageException("InvalidBirthday", line);
        if (entry.Guardian is not { } guardian || !Enum.IsDefined(guardian))
            throw new QueueMessageException("InvalidGuardian", line);
    }
}
