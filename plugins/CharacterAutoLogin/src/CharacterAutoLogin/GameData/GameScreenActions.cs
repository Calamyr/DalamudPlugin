namespace CharacterAutoLogin.GameData;

internal enum GameScreen { InGame, MainMenuScreen, CharacterScreen, Error, Movie }

internal sealed class GameScreenActions(Func<bool> trySkipMovie, Func<bool> tryDismissError)
{
    private GameScreen? lastScreen;
    private long enteredAt;
    private bool actionSent;

    public bool Update(bool running, GameScreen? screen, bool canAct, long now, int delaySeconds)
    {
        if (!running)
        {
            lastScreen = null;
            return false;
        }

        if (lastScreen != screen)
        {
            lastScreen = screen;
            enteredAt = now;
            actionSent = false;
        }

        if (actionSent || !canAct)
            return false;

        actionSent = screen switch
        {
            GameScreen.Movie => trySkipMovie(),
            GameScreen.Error when now - enteredAt >= Math.Max(0, delaySeconds) * 1000L => tryDismissError(),
            _ => false,
        };
        return actionSent;
    }
}
