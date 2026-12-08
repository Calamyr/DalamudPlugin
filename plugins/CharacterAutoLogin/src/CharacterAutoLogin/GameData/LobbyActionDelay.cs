namespace CharacterAutoLogin.GameData;

internal sealed class LobbyActionDelay
{
    private long? lastActionAt;

    public bool CanAct(bool running, long now, int delaySeconds)
    {
        if (!running)
        {
            lastActionAt = null;
            return false;
        }

        // Starting the run also starts the wait before its first action.
        lastActionAt ??= now;
        return now - lastActionAt.Value >= Math.Max(0, delaySeconds) * 1000L;
    }

    public void RecordAction(long now) => lastActionAt = now;
}
