using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Component.GUI;
using static CharacterAutoCreate.NativeCreationUi;

namespace CharacterAutoCreate;

internal enum CreationLobbyResult { Waiting, Started, AlreadyExists, CharacterLimit, WorldUnavailable, Unsupported }

internal sealed unsafe partial class CreationLobby(IGameGui gui, GameWorlds worlds, ClientNaming naming, CreationMovieEscape movie)
{
    private const string CharacterMenu = "_CharaSelectListMenu";
    private const string WorldMenu = "_CharaSelectWorldServer";
    private long nextAction;
    private string? settledCount;
    private long settledAt;
    private bool skippedMovie;
    private bool titleSent;
    private bool connectSent;
    private long returnConfirmationUntil;

    internal string? WaitingFor { get; private set; }

    private CreationLobbyResult WaitFor(string reason)
    {
        WaitingFor = reason;
        return CreationLobbyResult.Waiting;
    }

    // The lobby can display "Aegis (Legacy)" while the World sheet and queue use "Aegis".
    // Only remove this UI marker. Keep the queue name and all world ID checks intact.
    private static string? WorldNameFromLabel(string? label)
    {
        const string suffix = "(Legacy)";
        var name = label?.Trim();
        if (name != null && (name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase) ||
                             name.EndsWith("（Legacy）", StringComparison.OrdinalIgnoreCase)))
            return name[..^suffix.Length].TrimEnd();
        return name;
    }

    public void Reset()
    {
        WaitingFor = null;
        nextAction = 0;
        settledCount = null;
        skippedMovie = false;
        titleSent = connectSent = false;
        returnConfirmationUntil = 0;
    }

    public CreationLobbyResult Step(string world, string name, out IReadOnlySet<string>? existingHomeNames)
    {
        existingHomeNames = null;
        var now = Environment.TickCount64;
        if (now < nextAction)
            return CreationLobbyResult.Waiting;
        WaitingFor = null;
        if (naming.WorldSheetRegion is not (1 or 2 or 4) || worlds.GetNames().Count == 0)
            return CreationLobbyResult.Unsupported;
        if (worlds.Find(world) is not { } target)
            return CreationLobbyResult.WorldUnavailable;

        if (Find(gui, "SelectOk") != null || Find(gui, "Dialogue") != null ||
            Find(gui, "_CharaMakeReturn") != null || Find(gui, "_CharaMakeProgress") != null)
            return WaitFor("blocking dialog or character creator to close");
        var dialog = Find(gui, "SelectYesno");
        if (dialog != null)
        {
            if (now < returnConfirmationUntil && Find(gui, WorldMenu) == null &&
                (Find(gui, "_CharaSelectReturn") != null || Find(gui, CharacterMenu) != null) &&
                !HasConfirmationCheckbox(dialog) && RespondYesno(dialog, 0))
                returnConfirmationUntil = 0;
            return WaitFor("confirmation dialog to close");
        }

        if (Find(gui, "MovieStaffList") != null)
        {
            if (!skippedMovie)
                skippedMovie = movie.TrySkip();
            return WaitFor("title movie to end");
        }
        skippedMovie = false;

        var list = Find(gui, WorldMenu);
        var menu = Find(gui, CharacterMenu);
        if (menu == null && list == null)
        {
            settledCount = null;
            if (TryTitle(target.Center))
                nextAction = now + 5000;
            return WaitFor("character or world list to appear");
        }
        titleSent = connectSent = false;

        var current = menu == null ? null : worlds.Find(WorldNameFromLabel(ReadText(menu, 8)));
        var currentCenter = current?.Center;
#if !NET9_0
        if (naming.WorldSheetRegion == 1 && currentCenter == null && list != null)
            currentCenter = ReadWorldListCenter(list);
#endif
        if (naming.WorldSheetRegion == 1 && currentCenter.HasValue && currentCenter.Value != target.Center)
        {
            settledCount = null;
            var back = Find(gui, "_CharaSelectReturn");
            if (list != null && WorldMenuButton(list, 37, 8, 7))
                nextAction = now + 1000;
            else if (list == null && back != null && SendButton(Resolve(back, 4)))
            {
                returnConfirmationUntil = now + 15000;
                nextAction = now + 2000;
            }
            return WaitFor("return to the title to change data centers");
        }

        if (list != null)
        {
            settledCount = null;
            if (current?.Id == target.Id)
            {
                if (WorldMenuButton(list, 37, 8, 7))
                    nextAction = now + 1000;
            }
            else
                return SelectWorld(list, target, now);
            return WaitFor("world list to close");
        }

        if (current == null)
            return WaitFor("current world label");
        if (current.Value.Id != target.Id)
        {
            settledCount = null;
            if (WorldMenuButton(menu, 36, 4))
                nextAction = now + 1000;
            return WaitFor("world list to open");
        }

        // On a world switch the list, selected name, and character count settle on different frames.
        var count = ReadText(menu, 13);
        if (count != settledCount)
        {
            settledCount = count;
            settledAt = now;
        }
        if (count == null || now - settledAt < 600 || !TryReadCapacity(count, out var used, out var capacity))
            return WaitFor("stable character count");
        if (!TryReadRoster(menu, target.Id, used, name, out existingHomeNames))
            return WaitFor("world ID, roster and displayed characters to agree");
        if (existingHomeNames != null)
            return CreationLobbyResult.AlreadyExists;
        if (used == capacity)
            return CreationLobbyResult.CharacterLimit;
        var newCharacter = Resolve(menu, 5);
        if (!EnabledButton(newCharacter))
            return WaitFor("New Character button to be enabled");

        // FireCallback/DispatchEvent can return false after opening the modal. Transfer to the
        // creation phase once sent. That phase waits for the character-list confirmation and checkbox.
        if (naming.WorldSheetRegion == 1)
            Callback(menu, false, 29, 0, -1);
        else if (!SendButton(newCharacter))
            return CreationLobbyResult.Waiting;
        return CreationLobbyResult.Started;
    }

    internal static bool TryReadCapacity(string text, out int used, out int capacity)
    {
        used = capacity = 0;
        var slash = text.IndexOf('/');
        return slash > 0 && int.TryParse(text.AsSpan(0, slash), out used) &&
               int.TryParse(text.AsSpan(slash + 1), out capacity) && capacity > 0 && used >= 0 && used <= capacity;
    }

    private bool TryTitle(uint center)
    {
        var map = Find(gui, "TitleDCWorldMap");
        if (map != null)
        {
            if (connectSent || naming.WorldSheetRegion != 1 || center is < 1 or > 11)
                return false;
            // The title-map connection callback expects the logical lobby group.
            // The map and its background must be hidden before the lobby starts connecting.
            map->Hide(true, true, 0);
            var background = Find(gui, "TitleDCWorldMapBg");
            if (background != null)
                background->Hide(true, true, 0);
            titleSent = connectSent = true;
            Callback(map, false, 17, (int)center);
            if (gui.GetAddonByName("TitleDCWorldMap").Address == (nint)map)
                map->Close(true);
            return true;
        }

        var title = Find(gui, "_TitleMenu");
        if (titleSent || title == null)
            return false;
        returnConfirmationUntil = 0;
        titleSent = true;
        Callback(title, false, naming.WorldSheetRegion == 1 ? 5 : 4);
        return true;
    }

    private bool WorldMenuButton(AtkUnitBase* addon, int globalCommand, params uint[] path)
    {
        var node = Resolve(addon, path);
        if (naming.WorldSheetRegion != 1)
            return SendButton(node);
        if (!EnabledButton(node))
            return false;
        Callback(addon, false, globalCommand);
        return true;
    }

    private static bool EnabledButton(AtkResNode* node)
    {
        var button = node == null ? null : node->GetAsAtkComponentButton();
        return button != null && Visible(node) && button->IsEnabled && (node->NodeFlags & NodeFlags.Enabled) != 0;
    }

    private static bool SendButton(AtkResNode* node)
    {
        if (!EnabledButton(node) || Registered(node, AtkEventType.ButtonClick) == null)
            return false;
        AtkEventDispatcher.Event click = default;
        click.State.EventType = AtkEventType.ButtonClick;
        node->DispatchEvent(&click);
        return true;
    }
}
