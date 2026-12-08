using CharacterAutoLogin;
using CharacterAutoLogin.GameData;

var clock = new TestClock();
var login = new LoginCountdown(clock);
Check("idle", login.ButtonLabel == "Start");
login.Arm(10);
for (var elapsed = 0; elapsed < 10_000; elapsed++)
{
    clock.Now = elapsed;
    Check("countdown", !login.TryTakeRequest() && login.IsCounting && login.ButtonLabel == "Start");
}
clock.Now = 10_000;
Check("deadline", login.TryTakeRequest() && !login.IsCounting && login.ButtonLabel == "Pause");
Check("single dispatch", !login.TryTakeRequest() && login.IsRunning);
login.Pause();
Check("paused", !login.IsRunning && login.ButtonLabel == "Start" && !login.TryTakeRequest());
login.Arm(10);
login.Pause();
clock.Now += 10_000;
Check("cancelled countdown", !login.TryTakeRequest() && login.ButtonLabel == "Start");
login.Arm(10);
login.Start();
Check("manual start", login.TryTakeRequest() && login.ButtonLabel == "Pause" && !login.IsCounting);
clock.Now += 10_000;
Check("original deadline consumed", !login.TryTakeRequest());
var skips = 0;
var foreground = true;
var actions = new GameScreenActions(() =>
{
    if (!foreground) return false;
    skips++;
    return true;
}, () => false);
void UpdateMovie(GameScreen? screen)
{
    var previous = skips;
    var acted = actions.Update(login.IsRunning, screen, true, clock.Now, 0);
    Check("movie action reported", acted == (skips > previous));
}

UpdateMovie(GameScreen.MainMenuScreen);
UpdateMovie(GameScreen.Movie);
UpdateMovie(GameScreen.Movie);
Check("one Escape per movie", skips == 1 && login.ButtonLabel == "Pause");
UpdateMovie(null);
UpdateMovie(GameScreen.CharacterScreen);
UpdateMovie(GameScreen.Error);
UpdateMovie(GameScreen.InGame);
UpdateMovie(GameScreen.MainMenuScreen);
Check("no input on other screens", skips == 1);
UpdateMovie(GameScreen.Movie);
Check("second movie in the same run", skips == 2);
UpdateMovie(GameScreen.MainMenuScreen);
foreground = false;
UpdateMovie(GameScreen.Movie);
login.Pause();
foreground = true;
UpdateMovie(GameScreen.Movie);
Check("paused while waiting for focus", skips == 2);
login.Start();
Check("manual restart", login.TryTakeRequest());
UpdateMovie(GameScreen.Movie);
Check("resume during the movie", skips == 3);
Console.WriteLine("Countdown, persistent running, successive movies and pause passed.");
CheckActionDelay();
CharacterScreenChecks.Run();
ProfileStoreChecks.Run();
LegacySettingsChecks.Run();
LauncherAccountChecks.Run();

static void CheckActionDelay()
{
    var delay = new LobbyActionDelay();
    Check("paused before start", !delay.CanAct(false, 10, 2));
    Check("first action waits after start", !delay.CanAct(true, 100, 2));
    Check("first action before deadline", !delay.CanAct(true, 2099, 2));
    Check("first action at deadline", delay.CanAct(true, 2100, 2));
    delay.RecordAction(2100);
    Check("raised delay uses previous action", !delay.CanAct(true, 4100, 5));
    Check("reduced delay uses previous action", delay.CanAct(true, 4101, 1));
    delay.RecordAction(4101);
    Check("zero delay takes effect immediately", delay.CanAct(true, 4101, 0));
    Check("pause stops actions", !delay.CanAct(false, 5000, 0));
    Check("restart starts a new delay", !delay.CanAct(true, 20000, 2));
    Check("restart before deadline", !delay.CanAct(true, 21999, 2));
    Check("restart at deadline", delay.CanAct(true, 22000, 2));
    Check("zero-delay first action", new LobbyActionDelay().CanAct(true, 0, 0));
}

static void Check(string stage, bool passed)
{
    if (!passed)
        throw new InvalidOperationException(stage);
}

sealed class TestClock : TimeProvider
{
    public long Now { get; set; }
    public override long TimestampFrequency => 1000;
    public override long GetTimestamp() => Now;
}
