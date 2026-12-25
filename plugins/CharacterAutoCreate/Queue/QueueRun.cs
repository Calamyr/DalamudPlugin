using Dalamud.Plugin.Services;

namespace CharacterAutoCreate;

internal sealed class QueueRun(
    IReadOnlyList<CharacterEntry> entries, ClientNaming naming, List<string> backupNames,
    IClientState client, IObjectTable objects, IPluginLog log, CreationLobby lobby,
    CreationAppearance appearance, CreationFinish finish, CreationMovieEscape movie, GameWorlds worlds, TimeProvider clock)
{
    private enum Phase { Lobby, Create, Enter, Leave, Return }

    private CharacterEntry? current;
    private string? candidate;
    private Phase phase;
    private bool running;
    private bool? hasWork;
    private readonly Dictionary<uint, DateTimeOffset> limitedCentersUntil = [];
    private long nextPoll;
    private long lastProgress;
    private long reachedLobbyAt;
    private static readonly StringComparer Names = StringComparer.OrdinalIgnoreCase;

    public CharacterEntry? ActiveEntry => running ? current : null;
    public string? CurrentName => candidate;
    public bool CanStart => !running && (current != null || (hasWork ??= entries.Any(
        row => row.ReturnPending || row.Status is CreationStatus.Creating or CreationStatus.Pending)));
    public int ProgressRevision { get; private set; }
    public string ProgressKey { get; private set; } = "SelectLobbyWorld";
    public string? PauseReason { get; private set; }

    public void Start()
    {
        if (!CanStart) return;
        for (var i = 0; i < entries.Count; i++)
            if (!entries[i].ReturnPending && entries[i].Status is CreationStatus.Pending or CreationStatus.Creating)
                QueueImport.Validate(entries[i], naming, i + 1);
        if (naming.Style is null) throw new QueueMessageException("UnknownClient");
        if (PauseReason == "QueueStalled" && current != null)
        {
            if (phase == Phase.Lobby) lobby.Reset();
            if (phase == Phase.Create && current.SubmittedName == null) SetPhase(Phase.Return);
        }
        running = true;
        PauseReason = null;
        lastProgress = Environment.TickCount64;
        reachedLobbyAt = 0;
        if (current == null) SelectNext();
    }

    public void Pause()
    {
        running = false;
        movie.Release();
    }

    public void Refresh()
    {
        ProgressRevision++;
        hasWork = null;
        if (entries.Count == 0)
        {
            limitedCentersUntil.Clear();
            hasWork = false;
        }
        else if (current == null || entries.Contains(current)) return;

        Pause();
        current = null;
        candidate = null;
        PauseReason = null;
        nextPoll = reachedLobbyAt = 0;
        ResetCreationSteps();
        SetPhase(Phase.Lobby);
    }

    private void ResetCreationSteps()
    {
        lobby.Reset();
        appearance.Reset();
        finish.Reset();
    }

    private void SelectNext(IReadOnlySet<string>? existingHomeNames = null)
    {
        ResetCreationSteps();
        var next = entries.FirstOrDefault(entry => entry.ReturnPending || entry.Status == CreationStatus.Creating);
        if (next == null)
        {
            foreach (var pending in entries)
            {
                if (pending.Status != CreationStatus.Pending) continue;
                // Only the current frame's verified home-world roster can complete subsequent rows.
                if (existingHomeNames == null || !Names.Equals(pending.World, current?.World) ||
                    pending.SubmittedName != null || pending.RejectedNames.Count != 0 || !existingHomeNames.Contains(pending.Name))
                {
                    next = pending;
                    break;
                }
                pending.Status = CreationStatus.Completed;
            }
        }
        current = next;
        hasWork = current != null;
        if (current is not { } row)
        {
            candidate = null;
            Pause();
            return;
        }

        candidate = row.SubmittedName ?? NextName(row);
        reachedLobbyAt = 0;
        if (row.ReturnPending)
            SetPhase(row.Status == CreationStatus.Completed ? Phase.Leave : Phase.Return);
        else if (row.SubmittedName != null)
        {
            finish.RestoreSubmission(row.World);
            SetPhase(Phase.Enter);
        }
        else if (client.IsLoggedIn)
            SetPhase(Phase.Leave);
        else
            SetPhase(row.Status == CreationStatus.Creating ? Phase.Return : Phase.Lobby);
    }

    private string? NextName(CharacterEntry row)
    {
        if (!string.IsNullOrWhiteSpace(row.Name) && !row.RejectedNames.Contains(row.Name, Names))
            return row.Name;
        if (!row.UseBackupName) return null;
        // A fallback cannot take another row's requested or already-created name on this world.
        var unavailable = new HashSet<string>(row.RejectedNames, Names);
        foreach (var other in entries.Where(e => Names.Equals(e.World, row.World)))
        {
            unavailable.Add(other.Name);
            if (other.SubmittedName != null) unavailable.Add(other.SubmittedName);
            unavailable.UnionWith(other.RejectedNames);
        }
        return backupNames.FirstOrDefault(name => !string.IsNullOrWhiteSpace(name) && !unavailable.Contains(name));
    }

    public void Update()
    {
        movie.Update();
        if (!running || current is not { } row) return;
        var now = Environment.TickCount64;
        if (now < nextPoll) return;
        nextPoll = now + 300;
        try
        {
            if (row.Status == CreationStatus.Pending && IsDataCenterLimited(row.World))
            {
                FinishRow(row, CreationStatus.DataCenterDailyLimit, false);
                return;
            }
            switch (phase)
            {
                case Phase.Lobby: SelectWorld(row); break;
                case Phase.Create: Create(row); break;
                case Phase.Enter: WaitForLogin(row); break;
                case Phase.Leave:
                    if (row.Status == CreationStatus.Completed && MatchesSubmittedPlayer(row) == false)
                        StopWith("QueueCharacterMismatch");
                    else if (finish.LeaveGame()) Returned(row);
                    break;
                case Phase.Return:
                    if (finish.ReturnToList()) Returned(row);
                    break;
            }
            if (phase is Phase.Enter or Phase.Leave)
                lastProgress = Math.Max(lastProgress, finish.LastOpeningAction);
            if (running && now - lastProgress > 120_000)
            {
                if (phase == Phase.Lobby)
                    log.Warning("Lobby timeout in process {ProcessId} for {World}. Waiting for {Reason}.",
                        System.Environment.ProcessId, row.World, lobby.WaitingFor ?? "lobby transition");
                StopWith("QueueStalled");
            }
        }
        catch (Exception ex)
        {
            log.Error(ex, "Paused character creation during {Step}.", ProgressKey);
            StopWith("QueueActionError");
        }
    }

    private void SelectWorld(CharacterEntry row)
    {
        if (client.IsLoggedIn) { SetPhase(Phase.Leave); return; }
        if (candidate == null)
        {
            FinishRow(row, row.RejectedNames.Count == 0 ? CreationStatus.NoBackupNames : CreationStatus.NameTaken, false);
            return;
        }
        switch (lobby.Step(row.World, row.Name, out var existingHomeNames))
        {
            case CreationLobbyResult.AlreadyExists:
                FinishRow(row, CreationStatus.Completed, false, existingHomeNames);
                break;
            case CreationLobbyResult.Started:
                row.Status = CreationStatus.Creating;
                SetPhase(Phase.Create);
                break;
            case CreationLobbyResult.CharacterLimit: FinishRow(row, CreationStatus.CharacterLimit, false); break;
            case CreationLobbyResult.WorldUnavailable: FinishRow(row, CreationStatus.WorldUnavailable, false); break;
            case CreationLobbyResult.Unsupported: StopWith("QueueUnsupported"); break;
        }
    }

    private void Create(CharacterEntry row)
    {
        if (client.IsLoggedIn || candidate == null) { StopWith("QueueUnexpectedScreen"); return; }
        if (!row.UseBackupName && !Names.Equals(candidate, row.Name))
        {
            FinishRow(row, CreationStatus.NameTaken, true);
            return;
        }
        var result = finish.Update(row.World, candidate, naming.Style!.Value, () =>
        {
            row.SubmittedName = candidate;
            SetPhase(Phase.Enter);
        });
        switch (result)
        {
            case FinishOutcome.None: break;
            case FinishOutcome.SelectingWorld: Progress("SelectCreationWorld"); return;
            case FinishOutcome.Naming: Progress("EnterName"); return;
            case FinishOutcome.Submitted: SetPhase(Phase.Enter); return;
            case FinishOutcome.NameRejected: RejectName(row); return;
            case FinishOutcome.WorldUnavailable: FinishRow(row, CreationStatus.WorldUnavailable, true); return;
            case FinishOutcome.CharacterLimit: FinishRow(row, CreationStatus.CharacterLimit, true); return;
            case FinishOutcome.DataCenterDailyLimit: RecordDataCenterLimit(row); return;
            default: StopWith("QueueUnexpectedScreen"); return;
        }

        var action = appearance.Tick(row, out var step);
        if (action == AppearanceResult.OtherScreen)
        {
            // A rejection may return to the roster instead of reopening the name editor.
            if (finish.ReturnedAfterNameRejection) Returned(row);
            return;
        }
        Progress(step);
        if (action == AppearanceResult.Acted) lastProgress = Environment.TickCount64;
        if (action == AppearanceResult.SelectionUnavailable) StopWith("CreationSelectionUnavailable");
        if (action == AppearanceResult.SlotUnavailable)
            FinishRow(row, CreationStatus.AppearanceUnavailable, true);
    }

    private void WaitForLogin(CharacterEntry row)
    {
        if (client.IsLoggedIn)
        {
            var matches = MatchesSubmittedPlayer(row);
            if (matches == true)
            {
                // Do not spend a backup just for submitting it. Verify both character and home world.
                ConsumeName(row.SubmittedName!);
                FinishRow(row, CreationStatus.Completed, true);
            }
            else if (matches == false)
                StopWith("QueueCharacterMismatch");
            else if (row.SubmittedName != null)
                finish.AdvanceOpening();
            return;
        }

        switch (finish.PollSubmission())
        {
            case FinishOutcome.NameRejected: RejectName(row); return;
            case FinishOutcome.WorldUnavailable: FinishRow(row, CreationStatus.WorldUnavailable, true); return;
            case FinishOutcome.CharacterLimit: FinishRow(row, CreationStatus.CharacterLimit, true); return;
            case FinishOutcome.DataCenterDailyLimit: RecordDataCenterLimit(row); return;
            case FinishOutcome.Blocked: StopWith("QueueUnexpectedScreen"); return;
            case FinishOutcome.LoginQueue:
                // A busy world's login queue can legitimately take many minutes.
                reachedLobbyAt = 0;
                lastProgress = Environment.TickCount64;
                return;
        }
        if ((row.SubmittedName != null && finish.AdvanceOpening()) || !finish.IsAtListOrTitle)
        {
            reachedLobbyAt = 0;
            return;
        }
        var now = Environment.TickCount64;
        if (reachedLobbyAt == 0) reachedLobbyAt = now;
        if (now - reachedLobbyAt >= 10_000)
            FinishRow(row, CreationStatus.Unconfirmed, false);
    }

    private bool? MatchesSubmittedPlayer(CharacterEntry row)
    {
        if (!client.IsLoggedIn || objects.LocalPlayer is not { } player) return null;
        var home = player.HomeWorld.ValueNullable?.Name.ExtractText();
        if (string.IsNullOrWhiteSpace(home) || string.IsNullOrWhiteSpace(player.Name.TextValue)) return null;
        return Names.Equals(player.Name.TextValue, row.SubmittedName) && Names.Equals(home, row.World);
    }

    private void RecordDataCenterLimit(CharacterEntry row)
    {
        if (worlds.FindCreationDataCenter(row.World) is { } center)
            limitedCentersUntil[center] = clock.GetUtcNow().AddDays(1);
        FinishRow(row, CreationStatus.DataCenterDailyLimit, true);
    }

    private bool IsDataCenterLimited(string world)
    {
        if (limitedCentersUntil.Count == 0 || worlds.FindCreationDataCenter(world) is not { } center ||
            !limitedCentersUntil.TryGetValue(center, out var expires)) return false;
        if (clock.GetUtcNow() < expires) return true;
        limitedCentersUntil.Remove(center);
        return false;
    }

    private void ConsumeName(string name) => backupNames.RemoveAll(item => Names.Equals(item, name));

    private void RejectName(CharacterEntry row)
    {
        if (candidate != null)
        {
            ConsumeName(candidate);
            if (!row.RejectedNames.Contains(candidate, Names)) row.RejectedNames.Add(candidate);
        }
        row.SubmittedName = null;
        reachedLobbyAt = 0;
        candidate = NextName(row);
        if (candidate == null) { FinishRow(row, CreationStatus.NameTaken, true); return; }
        SetPhase(Phase.Create);
        Progress("EnterName");
    }

    private void FinishRow(CharacterEntry row, CreationStatus status, bool returnPending, IReadOnlySet<string>? existingHomeNames = null)
    {
        row.Status = status;
        row.ReturnPending = returnPending;
        if (status == CreationStatus.Completed) ProgressRevision++;
        if (status is not (CreationStatus.Completed or CreationStatus.Unconfirmed)) row.SubmittedName = null;
        if (returnPending)
            SetPhase(status == CreationStatus.Completed ? Phase.Leave : Phase.Return);
        else
            SelectNext(existingHomeNames);
    }

    private void Returned(CharacterEntry row)
    {
        if (row.ReturnPending)
        {
            row.ReturnPending = false;
            SelectNext();
            return;
        }
        if (row.Status != CreationStatus.Pending && row.Status != CreationStatus.Creating)
        {
            SelectNext();
            return;
        }
        ResetCreationSteps();
        SetPhase(Phase.Lobby);
    }

    private void StopWith(string reason)
    {
        PauseReason = reason;
        Pause();
    }

    private void SetPhase(Phase next)
    {
        phase = next;
        lastProgress = Environment.TickCount64;
        Progress(next switch
        {
            Phase.Lobby => "SelectLobbyWorld", Phase.Create => "CreateCharacter", Phase.Enter => "EnterGame",
            Phase.Leave => "LogOut", _ => "ReturnToList",
        });
    }

    private void Progress(string key)
    {
        if (ProgressKey != key) lastProgress = Environment.TickCount64;
        ProgressKey = key;
    }
}
