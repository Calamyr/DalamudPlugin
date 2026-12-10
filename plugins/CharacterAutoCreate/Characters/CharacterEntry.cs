namespace CharacterAutoCreate;

internal enum CreationStatus
{
    Pending, Creating, Completed, NeedsAttention,
    NameTaken, WorldUnavailable, CharacterLimit, AppearanceUnavailable, NoBackupNames, Unconfirmed,
    DataCenterDailyLimit,
}

internal sealed class CharacterEntry
{
    public string Name { get; init => field = value ?? ""; } = "";
    public required string World { get; init; }
    public bool UseBackupName { get => string.IsNullOrWhiteSpace(Name) || field; set; }
    public int AppearanceSlot { get; init; }
    public StartingClass? Class { get; init; }
    public CharacterBirthday? Birthday { get; init; }
    public GuardianDeity? Guardian { get; init; }
    public CreationStatus Status { get; set; } = CreationStatus.Pending;
    public string? SubmittedName { get; set; }
    public List<string> RejectedNames { get; } = [];
    public bool ReturnPending { get; set; }
}
