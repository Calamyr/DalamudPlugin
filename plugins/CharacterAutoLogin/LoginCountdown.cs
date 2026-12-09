namespace CharacterAutoLogin;

internal sealed class LoginCountdown(TimeProvider clock)
{
    public const int MinimumSeconds = 1;
    private long? started;
    private TimeSpan duration;
    private bool requested;

    public bool IsCounting => started.HasValue;
    public bool InLobby { get; private set; }
    public bool IsRunning { get; private set; }
    public string ButtonLabel => IsRunning ? "Pause" : "Start";

    public (float Fraction, int SecondsLeft) Progress
    {
        get
        {
            if (started is not { } timestamp || duration <= TimeSpan.Zero)
                return (1, 0);

            var remaining = Math.Max(0, (duration - clock.GetElapsedTime(timestamp)).TotalSeconds);
            return ((float)Math.Clamp(1 - remaining / duration.TotalSeconds, 0, 1), (int)Math.Ceiling(remaining));
        }
    }

    public void EnterLobby(bool autoLogin, int seconds)
    {
        if (InLobby)
            return;
        InLobby = true;
        if (autoLogin)
            Arm(seconds);
    }

    public void LeaveLobby()
    {
        Pause();
        InLobby = false;
    }

    public void Arm(int seconds)
    {
        if (!InLobby)
            return;
        IsRunning = false;
        requested = false;
        duration = TimeSpan.FromSeconds(Math.Max(MinimumSeconds, seconds));
        started = clock.GetTimestamp();
    }

    public void Pause()
    {
        IsRunning = false;
        started = null;
        requested = false;
    }

    public void Start()
    {
        if (!InLobby || IsRunning)
            return;

        started = null;
        requested = true;
    }

    public bool TryTakeRequest()
    {
        if (started is { } timestamp && clock.GetElapsedTime(timestamp) >= duration)
            Start();

        if (!requested)
            return false;

        requested = false;
        IsRunning = true;
        return true;
    }
}
