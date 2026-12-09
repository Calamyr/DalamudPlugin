using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using CharacterAutoLogin.Accounts;
using CharacterAutoLogin.GameData;
using CharacterAutoLogin.UI;

namespace CharacterAutoLogin;

public sealed class Plugin : IDalamudPlugin
{
    private const string Command = "/characterautologin";
    private const int LobbyPollMilliseconds = 250;
    private readonly IDalamudPluginInterface pluginInterface;
    private readonly ICommandManager commands;
    private readonly IFramework framework;
    private readonly IClientState clientState;
    private readonly IPluginLog log;
    private readonly GameScreenDetector screenDetector;
    private readonly MovieEscape movieEscape = new();
    private readonly LobbyActionDelay actionDelay = new();
    private readonly WindowSystem windows = new("CharacterAutoLogin");
    private readonly AccountWindow settings;
    private GameScreen? screen;
    private readonly GameScreenActions actions;
    private readonly TitleMenuActions titleMenu;
    private readonly CharacterScreenActions characterScreen;
    private readonly WorldCatalog catalog;
    private readonly TimingSettings timing;
    private bool movieExitPending;
    private bool wasInLobby;
    private long nextLobbyPoll;

    public Plugin(IDalamudPluginInterface pluginInterface, ICommandManager commands, IDataManager data,
        IFramework framework, IClientState clientState, IGameGui gameGui, ICondition condition, IPluginLog log)
    {
        this.pluginInterface = pluginInterface;
        this.commands = commands;
        this.framework = framework;
        this.clientState = clientState;
        this.log = log;
        var lobby = new CharacterLobby(gameGui);
        actions = new GameScreenActions(TrySkipMovie, lobby.TryDismissError);
        screenDetector = new GameScreenDetector(gameGui, condition);
        var configDirectory = pluginInterface.GetPluginConfigDirectory();
        try
        {
            LegacySettings.Import(configDirectory, pluginInterface.ConfigFile.FullName);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log.Warning(ex, "Could not import settings from Stellar Auto Login.");
        }
        var directory = Path.Combine(configDirectory, "profiles");
        var stellarUid = Environment.GetEnvironmentVariable("STELLAR_ACCOUNT_UID");
        timing = pluginInterface.GetPluginConfig() as TimingSettings ?? new TimingSettings();
        titleMenu = new TitleMenuActions(gameGui, log);
        catalog = new WorldCatalog(data);
        characterScreen = new CharacterScreenActions(lobby, catalog.FindGlobalCenter);
        settings = new AccountWindow(new ProfileStore(directory), catalog,
            region => LauncherAccount.Resolve(region, stellarUid,
                () => LauncherSession.Read(typeof(IDalamudPluginInterface).Assembly, region)),
            timing, () => pluginInterface.SavePluginConfig(timing));
        windows.AddWindow(settings);
        pluginInterface.UiBuilder.Draw += windows.Draw;
        pluginInterface.UiBuilder.OpenConfigUi += Open;
        pluginInterface.UiBuilder.OpenMainUi += Open;
        commands.AddHandler(Command, new CommandInfo((_, _) => Open())
        {
            HelpMessage = "Open Character Auto Login account settings.",
        });
        framework.Update += UpdateScreen;
    }

    private void Open() => settings.Open();

    private void UpdateScreen(IFramework _)
    {
        var inLobby = !clientState.IsLoggedIn;
        // Release the simulated key on time even between lobby polls.
        if (movieEscape.HandlingEscape)
            movieEscape.Update(inLobby && screen == GameScreen.Movie);
        if (!inLobby && !wasInLobby)
            return;

        var now = Environment.TickCount64;
        if (wasInLobby != inLobby)
        {
            nextLobbyPoll = 0;
            if (!inLobby)
            {
                settings.LeaveLobby();
                movieExitPending = false;
            }
            settings.IsOpen = inLobby;
            pluginInterface.UiBuilder.DisableAutomaticUiHide = inLobby;
            wasInLobby = inLobby;
        }
        if (now < nextLobbyPoll)
            return;
        nextLobbyPoll = now + LobbyPollMilliseconds;

        // A paused or counting session needs only the clock. Scan again before starting.
        var scan = inLobby && (!settings.HasLobbySession || settings.IsRunning || movieExitPending);
        var next = !inLobby ? GameScreen.InGame : scan ? screenDetector.ReadLobby() : screen;
        if (inLobby && settings.TakeStartRequest(next))
        {
            if (!scan)
                next = screenDetector.ReadLobby();
            log.Information("Started monitoring lobby screens.");
        }

        // The movie can unload several frames before the title menu is ready.
        if (movieExitPending && next.HasValue && next != GameScreen.Movie && !movieEscape.HandlingEscape)
        {
            log.Information("After movie skip: screen={Screen}, windowOpen={Open}, windowFocused={Focused}",
                next.Value, settings.IsOpen, settings.IsFocused);
            movieExitPending = false;
        }

        var skippingMovie = movieExitPending || next == GameScreen.Movie && settings.IsRunning;
        settings.RespectCloseHotkey = !(skippingMovie || movieEscape.HandlingEscape);
        var running = settings.IsRunning;
        var canAct = actionDelay.CanAct(running, now, timing.ActionDelaySeconds);
        var screenAction = actions.Update(running, next, canAct, now, timing.ActionDelaySeconds);
        var titleAction = titleMenu.Update(running, next, settings.CurrentProfile, canAct && !movieEscape.HandlingEscape);
        var characterAction = UpdateCharacterScreen(next, canAct, now);
        if (screenAction || titleAction || characterAction)
            actionDelay.RecordAction(Environment.TickCount64);
        if (screenAction && next == GameScreen.Error)
            log.Information("Clicked OK on the lobby error dialog.");

        if (next is null)
        {
            screen = null;
            return;
        }

        if (screen == next)
            return;

        log.Information("Game screen: {Previous} -> {Current}", screen?.ToString() ?? "Unclassified", next.Value);
        screen = next;
    }

    private bool UpdateCharacterScreen(GameScreen? next, bool canAct, long now)
    {
        var profile = settings.CurrentProfile;
        var region = profile?.Key.Region ?? GameRegion.Global;
        uint center = 0;
        string? world = null;
        if (settings.IsRunning && next == GameScreen.CharacterScreen && profile != null &&
            ClientRegion.Read() == region && (region == GameRegion.China || profile.DataCenter is >= 1 and <= 11))
        {
            center = profile.DataCenter;
            world = catalog.FindWorld(region, center, profile.World);
        }

        return characterScreen.Update(settings.IsRunning, next, profile?.Key.Fingerprint, world,
            profile?.CharacterSlot ?? Profile.FirstCharacterSlot, canAct, now,
            center, region, profile?.World ?? 0);
    }

    private bool TrySkipMovie()
    {
        if (!movieEscape.TryPress())
            return false;

        movieExitPending = true;
        log.Information("Sent Escape to skip the title movie. Window open={Open}, focused={Focused}",
            settings.IsOpen, settings.IsFocused);
        return true;
    }

    public void Dispose()
    {
        framework.Update -= UpdateScreen;
        movieEscape.Release();
        commands.RemoveHandler(Command);
        pluginInterface.UiBuilder.OpenMainUi -= Open;
        pluginInterface.UiBuilder.OpenConfigUi -= Open;
        pluginInterface.UiBuilder.Draw -= windows.Draw;
        windows.RemoveAllWindows();
    }
}
