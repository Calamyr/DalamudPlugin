using CharacterAutoCreate.UI;
using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;

namespace CharacterAutoCreate;

public sealed class Plugin : IDalamudPlugin
{
    private const string Command = "/characterautocreate";
    private readonly IDalamudPluginInterface pluginInterface;
    private readonly ICommandManager commands;
    private readonly IFramework framework;
    private readonly CreationMovieEscape movie = new();
    private readonly WindowSystem windows = new("CharacterAutoCreate");
    private readonly CreationWindow window;
    private readonly List<CharacterEntry> entries = [];
    private List<string> backupNames = [];
    private readonly QueueRun queueRun;
    private readonly ClientNaming naming;
    private readonly CommandInfo commandInfo;

    public Plugin(IDalamudPluginInterface pluginInterface, ICommandManager commands, ITextureProvider textures,
        IDataManager data, IFramework framework, IClientState client, IObjectTable objects, ICondition condition,
        IGameGui gameGui, IPluginLog log, ISeStringEvaluator evaluator)
    {
        this.pluginInterface = pluginInterface;
        this.commands = commands;
        this.framework = framework;
        var text = PluginText.ForLanguage(pluginInterface.UiLanguage);
        naming = ClientNaming.Detect(data);
        var worlds = new GameWorlds(data, naming);
        queueRun = new QueueRun(entries, naming, () => backupNames, client, objects, log,
            new CreationLobby(gameGui, worlds, naming, movie), new CreationAppearance(gameGui, data, evaluator),
            new CreationFinish(gameGui, data, client, condition, movie), movie, worlds, TimeProvider.System);
        var manual = new ManualEntryDialog(naming, AddManual, worlds.GetNames);
        var backups = new BackupNamesDialog(naming, () => backupNames, names => backupNames = names);
        window = new CreationWindow(entries, Import, RemoveRows, textures, queueRun, text, manual, backups);
        windows.AddWindow(window);
        pluginInterface.UiBuilder.Draw += windows.Draw;
        pluginInterface.UiBuilder.OpenMainUi += Open;
        pluginInterface.UiBuilder.OpenConfigUi += Open;
        commandInfo = new CommandInfo((_, _) => Open()) { HelpMessage = text["CommandHelp"] };
        commands.AddHandler(Command, commandInfo);
        pluginInterface.LanguageChanged += OnLanguageChanged;
        framework.Update += Update;
    }

    private void Update(IFramework _)
    {
        queueRun.Update();
        window.RespectCloseHotkey = !movie.HandlingEscape;
    }

    private void OnLanguageChanged(string code)
    {
        var text = PluginText.ForLanguage(code);
        window.SetLanguage(text);
        commandInfo.HelpMessage = text["CommandHelp"];
    }

    private void Open()
    {
        window.IsOpen = true;
        window.BringToFront();
    }

    private void Import(string text) => Append(QueueImport.Parse(text, entries, naming));

    private void AddManual(CharacterEntry entry)
    {
        QueueImport.ValidateManual(entry, entries, naming);
        Append([entry]);
    }

    private void Append(IReadOnlyList<CharacterEntry> additions)
    {
        entries.AddRange(additions);
        queueRun.Refresh();
    }

    private void RemoveRows(IReadOnlySet<int> indices)
    {
        var index = 0;
        if (entries.RemoveAll(_ => indices.Contains(index++)) > 0)
            queueRun.Refresh();
    }

    public void Dispose()
    {
        framework.Update -= Update;
        queueRun.Pause();
        pluginInterface.LanguageChanged -= OnLanguageChanged;
        commands.RemoveHandler(Command);
        pluginInterface.UiBuilder.OpenConfigUi -= Open;
        pluginInterface.UiBuilder.OpenMainUi -= Open;
        pluginInterface.UiBuilder.Draw -= windows.Draw;
        windows.RemoveAllWindows();
    }
}
