using CharacterAutoLogin.Accounts;
using CharacterAutoLogin.GameData;

internal static class CharacterScreenChecks
{
    private const uint Dynamis = 11;
    private const string World = "Golem";
    private const string SelectGolem = "world Global 401 Golem";
    private const string TargetName = "Target Character";
    private const string OtherName = "Other Character";

    public static void Run()
    {
        SwitchDataCenter();
        SwitchDataCenterWithoutWorld();
        SwitchWorldBeforeSelecting();
        SwitchChineseWorldById();
        CloseWorldListBeforeSelecting();
        ConfirmOnlyConfiguredCharacter();
        DelayAcrossMovieAndCharacterSelection();
        DismissEachReadyErrorOnce();
        RespectScreenAndProfile();
        Console.WriteLine("Character screen, center and world changes, character selection, confirmation and pause passed.");
    }

    private static void SwitchDataCenter()
    {
        var lobby = new Lobby { CurrentWorld = "Unrecognized" };
        lobby.Characters[0] = TargetName;
        lobby.Frame(0);
        lobby.Frame(6000);
        lobby.Expect();
        lobby.CurrentWorld = "Siren";
        lobby.IsBlocked = true;
        lobby.Frame(12000);
        lobby.Expect();
        lobby.IsBlocked = false;
        lobby.IsWorldListVisible = true;
        lobby.Frame(18000);
        lobby.Frame(18016);
        lobby.Expect("close");
        lobby.IsWorldListVisible = false;
        lobby.Frame(24000);
        lobby.Frame(24016);
        lobby.Expect("close", "return");
    }

    private static void SwitchDataCenterWithoutWorld()
    {
        var lobby = new Lobby { CurrentWorld = "Sargatanas", SelectedCharacter = TargetName };
        lobby.Characters[0] = TargetName;
        lobby.Frame(0, world: null);
        lobby.Frame(16, world: null);
        lobby.Expect("return");

        lobby.Frame(6000, screen: GameScreen.MainMenuScreen, world: null);
        lobby.CurrentWorld = "Maduin";
        lobby.Frame(12000, world: null);
        lobby.Frame(18000, world: null);
        lobby.Expect("return");
    }

    private static void SwitchWorldBeforeSelecting()
    {
        var lobby = new Lobby { CurrentWorld = "Maduin" };
        lobby.Frame(0, index: 8);
        lobby.Frame(16, index: 8);
        lobby.Expect("open");

        // The window can be visible before the target row is populated.
        lobby.IsWorldListVisible = true;
        lobby.Frame(6000, index: 8);
        lobby.Expect("open");
        lobby.WorldRowReady = true;
        lobby.Frame(12000, index: 8);
        lobby.Frame(12016, index: 8);
        lobby.Expect("open", SelectGolem);

        // Node 8 can still show the previous world just after the list closes.
        lobby.IsWorldListVisible = false;
        lobby.Frame(12032, screen: null, index: 8);
        lobby.Frame(12048, index: 8);
        lobby.Expect("open", SelectGolem);
        lobby.CurrentWorld = "GOLEM";
        lobby.SelectedCharacter = OtherName;
        lobby.Characters[0] = OtherName;
        lobby.Frame(18000, index: 8);
        lobby.Expect("open", SelectGolem);
        lobby.Characters[7] = TargetName;
        lobby.Frame(24000, index: 8);
        lobby.Frame(24016, index: 8);
        lobby.Expect("open", SelectGolem, "character 7");
    }

    private static void SwitchChineseWorldById()
    {
        const string target = "测试目标服";
        const string selection = "world China 1767 测试目标服";
        var lobby = new Lobby(_ => throw new InvalidOperationException("Unexpected Chinese world center lookup."))
        {
            CurrentWorld = "未收录的当前服",
            WorldRowReady = true,
        };
        lobby.Characters[0] = TargetName;
        void Frame(long now, string? world = target, bool running = true)
            => lobby.Frame(now, running: running, world: world, dataCenter: 52, region: GameRegion.China, worldId: 1767);

        Frame(0, world: null);
        lobby.IsWorldListVisible = true;
        Frame(6000, world: null);
        lobby.Expect();

        lobby.IsWorldListVisible = false;
        Frame(12000);
        lobby.Expect("open");
        lobby.IsWorldListVisible = true;
        lobby.CurrentWorld = null;
        Frame(18000, running: false);
        lobby.Expect("open");
        // On Start the list is already open, even though node 8 has not reappeared.
        Frame(24000);
        Frame(24016);
        lobby.Expect("open", selection);

        lobby.IsWorldListVisible = false;
        Frame(24300);
        lobby.CurrentWorld = "未收录的当前服";
        Frame(24600);
        lobby.Expect("open", selection);
        lobby.CurrentWorld = target;
        Frame(30000, running: false);
        lobby.Expect("open", selection);
        Frame(36000);
        lobby.Expect("open", selection, "character 0");
    }

    private static void CloseWorldListBeforeSelecting()
    {
        var lobby = new Lobby { CurrentWorld = World, IsWorldListVisible = true, SelectedCharacter = TargetName };
        lobby.Characters[0] = TargetName;
        lobby.Frame(1000, delay: 2);
        lobby.Frame(2999, delay: 2);
        lobby.Expect();
        lobby.Frame(3000, delay: 2);
        lobby.Expect("close");
        lobby.IsWorldListVisible = false;
        lobby.Frame(4999, delay: 2);
        lobby.Expect("close");
        lobby.Frame(5000, delay: 2);
        lobby.Expect("close", "character 0");
    }

    private static void DelayAcrossMovieAndCharacterSelection()
    {
        const string target = "测试目标服";
        const string scroll = "scroll China 1767 测试目标服";
        const string select = "world China 1767 测试目标服";
        var lobby = new Lobby
        {
            CurrentWorld = "测试当前服",
            MovieReady = true,
            WorldNeedsScroll = true,
            WorldRowReady = true,
        };
        lobby.Characters[0] = TargetName;
        void Frame(long now, GameScreen screen = GameScreen.CharacterScreen, bool newTarget = true)
            => lobby.Frame(now, screen, world: newTarget ? target : "原目标服", delay: 2,
                dataCenter: 52, region: GameRegion.China, worldId: newTarget ? 1767u : 1760u);

        Frame(0, GameScreen.Movie, false);
        Frame(1999, GameScreen.Movie, false);
        lobby.Expect();
        Frame(2000, GameScreen.Movie, false);
        lobby.Expect("escape");
        Frame(2500, GameScreen.MainMenuScreen, false);
        Frame(3999, newTarget: false);
        lobby.Expect("escape");
        Frame(4000, newTarget: false);
        lobby.Expect("escape", "open");

        lobby.IsWorldListVisible = true;
        Frame(4500);
        Frame(5999);
        lobby.Expect("escape", "open");
        Frame(6000);
        lobby.Expect("escape", "open", scroll);
        Frame(7999);
        lobby.Expect("escape", "open", scroll);
        Frame(8000);
        lobby.Expect("escape", "open", scroll, select);

        lobby.IsWorldListVisible = false;
        lobby.CurrentWorld = target;
        Frame(9999);
        lobby.Expect("escape", "open", scroll, select);
        Frame(10000);
        lobby.Expect("escape", "open", scroll, select, "character 0");
        lobby.IsYesnoVisible = true;
        lobby.SelectedCharacter = TargetName;
        lobby.LoginPrompt = true;
        Frame(11999);
        lobby.Expect("escape", "open", scroll, select, "character 0");
        Frame(12000);
        lobby.Expect("escape", "open", scroll, select, "character 0", "confirm 测试目标服 0");
    }

    private static void ConfirmOnlyConfiguredCharacter()
    {
        var lobby = new Lobby { CurrentWorld = World, SelectedCharacter = OtherName, IsYesnoVisible = true };
        lobby.Characters[0] = OtherName;
        lobby.Frame(0, index: 2);
        lobby.Expect();
        lobby.Characters[1] = TargetName;

        // Non-login Yes/No dialogs must never receive a response.
        lobby.Frame(6000, index: 2);
        lobby.Expect();
        lobby.LoginPrompt = true;
        lobby.SelectedCharacter = null;
        lobby.Frame(9000, index: 2);
        lobby.Expect();
        lobby.SelectedCharacter = OtherName;
        lobby.Frame(12000, index: 2);
        lobby.SelectedCharacter = TargetName;
        lobby.Frame(18000, index: 2);
        lobby.Expect("cancel Golem 1");

        lobby.IsYesnoVisible = false;
        lobby.Frame(24000, index: 2);
        lobby.Expect("cancel Golem 1", "character 1");
        lobby.IsYesnoVisible = true;
        lobby.Frame(30000, index: 2);
        lobby.SelectedCharacter = OtherName;
        lobby.Frame(36000, index: 2);
        lobby.Expect("cancel Golem 1", "character 1", "confirm Golem 1");

        // The queue overlays the character screen. Its Cancel button is left alone.
        lobby.IsYesnoVisible = false;
        lobby.IsBlocked = true;
        lobby.Frame(42000, screen: GameScreen.CharacterScreen, index: 2);
        lobby.Frame(48000, screen: GameScreen.CharacterScreen, index: 2);
        lobby.IsBlocked = false;
        lobby.Frame(49000, screen: GameScreen.CharacterScreen, index: 2);
        lobby.Expect("cancel Golem 1", "character 1", "confirm Golem 1");
    }

    private static void DismissEachReadyErrorOnce()
    {
        var lobby = new Lobby { CurrentWorld = World, MovieReady = true, ErrorButtonReady = true };
        lobby.Characters[0] = TargetName;
        void Frame(long now, GameScreen screen = GameScreen.Error, bool running = true)
            => lobby.Frame(now, screen, running, delay: 2);

        Frame(0, GameScreen.Movie);
        Frame(2000, GameScreen.Movie);
        Frame(3000);
        Frame(4999);
        lobby.Expect("escape");
        lobby.ErrorButtonReady = false;
        Frame(5000);
        lobby.Expect("escape");
        lobby.ErrorButtonReady = true;
        Frame(5500);
        Frame(10000);
        lobby.Expect("escape", "ok");

        Frame(11000, GameScreen.MainMenuScreen);
        Frame(12000);
        Frame(13999);
        lobby.Expect("escape", "ok");
        Frame(14000);
        lobby.Expect("escape", "ok", "ok");
        Frame(15000, GameScreen.MainMenuScreen);
        Frame(15500, running: false);
        Frame(17500, running: false);
        Frame(18000);
        Frame(19999);
        lobby.Expect("escape", "ok", "ok");
        Frame(20000);
        Frame(21999, GameScreen.CharacterScreen);
        lobby.Expect("escape", "ok", "ok", "ok");
        Frame(22000, GameScreen.CharacterScreen);
        lobby.Expect("escape", "ok", "ok", "ok", "character 0");

        var immediate = new Lobby { ErrorButtonReady = true };
        immediate.Frame(0, GameScreen.Error, delay: 0);
        immediate.Expect("ok");

        var adjusted = new Lobby { ErrorButtonReady = true };
        adjusted.Frame(0, GameScreen.Error, delay: 4);
        adjusted.Frame(1999, GameScreen.Error, delay: 2);
        adjusted.Expect();
        adjusted.Frame(2000, GameScreen.Error, delay: 2);
        adjusted.Expect("ok");
    }

    private static void RespectScreenAndProfile()
    {
        var lobby = new Lobby { CurrentWorld = World, SelectedCharacter = TargetName };
        lobby.Characters[0] = TargetName;
        lobby.Frame(0, screen: GameScreen.Movie);
        lobby.Frame(6000, screen: GameScreen.MainMenuScreen);
        lobby.Frame(12000, screen: GameScreen.Error);
        lobby.Frame(18000, screen: GameScreen.InGame);
        lobby.Frame(24000, screen: null);
        lobby.Frame(30000, account: null);
        lobby.Frame(36000, world: null);
        lobby.Frame(42000, index: 0);
        lobby.IsBlocked = true;
        lobby.Frame(48000);
        lobby.Expect();

        lobby.IsBlocked = false;
        lobby.Frame(54000);
        lobby.Frame(54016);
        lobby.Expect("character 0");
        lobby.IsYesnoVisible = true;
        lobby.LoginPrompt = true;
        lobby.Frame(60000, running: false);
        lobby.Frame(66000, running: false);
        lobby.Expect("character 0");
        lobby.IsYesnoVisible = false;
        lobby.Frame(72000);
        lobby.Expect("character 0", "character 0");
        lobby.Characters[1] = OtherName;
        lobby.Frame(78000, account: "second account", index: 2);
        lobby.Expect("character 0", "character 0", "character 1");
    }

    private sealed class Lobby : ICharacterLobby
    {
        private readonly List<string> callbacks = [];
        private readonly CharacterScreenActions actions;
        private readonly GameScreenActions screenActions;
        private readonly LobbyActionDelay actionDelay = new();
        public string?[] Characters { get; } = new string?[8];
        public string? CurrentWorld { get; set; }
        public string? SelectedCharacter { get; set; }
        public bool IsWorldListVisible { get; set; }
        public bool IsBlocked { get; set; }
        public bool IsYesnoVisible { get; set; }
        public bool LoginPrompt { get; set; }
        public bool MovieReady { get; set; }
        public bool ErrorButtonReady { get; set; }
        public bool WorldNeedsScroll { get; set; }
        public bool WorldRowReady { get; set; }

        public Lobby(Func<string, uint?>? getWorldCenter = null)
        {
            screenActions = new GameScreenActions(() => MovieReady && Record("escape"), () => ErrorButtonReady && Record("ok"));
            actions = new CharacterScreenActions(this, getWorldCenter ?? (world => world.ToUpperInvariant() switch
            {
                "GOLEM" or "MADUIN" => Dynamis,
                "SIREN" or "SARGATANAS" => 2u,
                _ => null,
            }));
        }

        public void Frame(long now, GameScreen? screen = GameScreen.CharacterScreen, bool running = true,
            string? account = "account", string? world = World, int index = 1, int delay = 0,
            uint dataCenter = Dynamis, GameRegion region = GameRegion.Global, uint worldId = 401)
        {
            var previous = callbacks.Count;
            var canAct = actionDelay.CanAct(running, now, delay);
            var screenActed = screenActions.Update(running, screen, canAct, now, delay);
            var lobbyActed = actions.Update(running, screen, account, world, index, canAct && !screenActed,
                now, dataCenter, region, world is null ? 0u : worldId);
            if (screenActed || lobbyActed)
                actionDelay.RecordAction(now);
            if (callbacks.Count - previous != (screenActed || lobbyActed ? 1 : 0))
                throw new InvalidOperationException($"Reported action does not match callbacks at {now} ms.");
        }

        public string? ReadCurrentWorld() => CurrentWorld;
        public string? ReadSelectedCharacter() => SelectedCharacter;
        public string? ReadCharacterName(int slot) => Characters[slot];
        public bool TryOpenWorldList() => Record("open");
        public bool TryCloseWorldList() => Record("close");
        public bool TryReturnToTitle() => Record("return");
        public WorldSelectionResult TrySelectWorld(GameRegion region, uint worldId, string world)
        {
            if (WorldNeedsScroll)
            {
                WorldNeedsScroll = false;
                Record($"scroll {region} {worldId} {world}");
                return WorldSelectionResult.Scrolled;
            }
            if (!WorldRowReady)
                return WorldSelectionResult.None;
            Record($"world {region} {worldId} {world}");
            return WorldSelectionResult.Selected;
        }
        public bool TrySelectCharacter(string world, int slot) => Record($"character {slot}");
        public bool TryRespondToLogin(string world, int slot, bool confirm)
            => LoginPrompt && Record($"{(confirm ? "confirm" : "cancel")} {world} {slot}");

        private bool Record(string action)
        {
            callbacks.Add(action);
            return true;
        }

        public void Expect(params string[] expected)
        {
            if (!callbacks.SequenceEqual(expected))
                throw new InvalidOperationException(
                    $"Expected [{string.Join(", ", expected)}], observed [{string.Join(", ", callbacks)}].");
        }
    }
}
