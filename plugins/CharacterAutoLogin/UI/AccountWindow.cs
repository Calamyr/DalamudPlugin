using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;
using CharacterAutoLogin.Accounts;
using CharacterAutoLogin.GameData;

namespace CharacterAutoLogin.UI;

internal sealed class AccountWindow : Window
{
    private readonly ProfileStore store;
    private readonly WorldCatalog catalog;
    private readonly Func<GameRegion, LauncherAccount?> identifyAccount;
    private readonly TimingSettings timing;
    private readonly Action saveTiming;
    private Profile? draft;
    private readonly LoginCountdown countdown = new(TimeProvider.System);
    private bool loaded;
    private float contentHeight;
    private string message = "";

    public AccountWindow(ProfileStore store, WorldCatalog catalog, Func<GameRegion, LauncherAccount?> identifyAccount,
        TimingSettings timing, Action saveTiming)
        : base("Character Auto Login###CharacterAutoLogin",
            ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoFocusOnAppearing)
    {
        this.store = store;
        this.catalog = catalog;
        this.identifyAccount = identifyAccount;
        this.timing = timing;
        this.saveTiming = saveTiming;
        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(275, 0),
            MaximumSize = new Vector2(275, float.MaxValue),
        };
    }

    public void Open()
    {
        if (!loaded)
            Reload();
        IsOpen = true;
        RequestFocus = true;
    }

    private void Reload()
    {
        var region = ClientRegion.Read();
        if (region is null)
        {
            message = "The current game region is unavailable.";
            return;
        }

        loaded = true;
        message = "";
        draft = null;
        try
        {
            var account = identifyAccount(region.Value);
            if (account is null)
            {
                message = "No supported launcher account was identified for this game.";
                return;
            }

            draft = store.Read(account.Key) ?? new Profile(account.Key, account.Label);
            if (draft.AutoLogin)
                countdown.Arm(timing.CountdownSeconds);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            message = "Could not read local account data.";
        }
    }

    public override void PreDraw()
    {
        ImGui.PushStyleColor(ImGuiCol.WindowBg, 0xf2252525u);
        ImGui.PushStyleColor(ImGuiCol.TitleBg, 0xff1d1d1du);
        ImGui.PushStyleColor(ImGuiCol.TitleBgActive, 0xff1d1d1du);
        ImGui.PushStyleColor(ImGuiCol.TitleBgCollapsed, 0xff1d1d1du);
        ImGui.PushStyleColor(ImGuiCol.ChildBg, 0x80202020u);
        ImGui.PushStyleColor(ImGuiCol.Border, 0xff383838u);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowRounding, 5f);
        ImGui.PushStyleVar(ImGuiStyleVar.ChildRounding, 8f);
        ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, 4f);
    }

    public override void PostDraw()
    {
        ImGui.PopStyleVar(3);
        ImGui.PopStyleColor(6);
    }

    public override void Draw()
    {
        DrawMenu();
        var verticalPadding = ImGui.GetStyle().WindowPadding.Y;
        var height = contentHeight > 0 ? contentHeight : ImGui.GetFrameHeightWithSpacing() * 6;
        if (ImGui.BeginChild("##Frame", new Vector2(0, height + verticalPadding * 2), true,
            ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse))
        {
            var top = ImGui.GetCursorPosY();
            if (draft is { } profile)
                DrawProfile(profile);
            if (message.Length > 0)
                ImGui.TextWrapped(message);
            contentHeight = Math.Max(ImGui.GetTextLineHeight(),
                ImGui.GetCursorPosY() - top - ImGui.GetStyle().ItemSpacing.Y);
        }
        ImGui.EndChild();
    }

    private void DrawMenu()
    {
        // Draw into the same popup as the built-in menu on Dalamud API 15.
        if (!ImGui.BeginPopup("WindowSystemContextActions", ImGuiWindowFlags.NoMove))
            return;

        var countdown = timing.CountdownSeconds;
        var delay = timing.ActionDelaySeconds;
        ImGui.SetNextItemWidth(105);
        ImGui.InputInt("Auto login countdown (s)", ref countdown);
        var countdownEdited = ImGui.IsItemDeactivatedAfterEdit();
        var countdownChanged = countdown != timing.CountdownSeconds;
        timing.CountdownSeconds = Math.Max(LoginCountdown.MinimumSeconds, countdown);
        ImGui.SetNextItemWidth(105);
        ImGui.InputInt("Action delay (s)", ref delay);
        var delayEdited = ImGui.IsItemDeactivatedAfterEdit();
        var delayChanged = delay != timing.ActionDelaySeconds;
        timing.ActionDelaySeconds = Math.Max(0, delay);
        if (countdownEdited || delayEdited || countdownChanged || delayChanged)
            saveTiming();
        ImGui.Separator();
        ImGui.EndPopup();
    }

    private void DrawProfile(Profile profile)
    {
        if (profile.Key.Launcher != Launcher.Stellar)
        {
            BeginField("Account");
            ImGui.TextUnformatted(profile.Label);
        }

        var original = profile;
        var enabled = profile.AutoLogin;
        BeginField("Auto login");
        if (ImGui.Checkbox("##AutoLogin", ref enabled))
        {
            profile = profile with { AutoLogin = enabled };
            if (!countdown.IsRunning)
            {
                if (enabled)
                    countdown.Arm(timing.CountdownSeconds);
                else
                    countdown.Pause();
            }
        }
        if (countdown.IsCounting)
        {
            ImGui.SameLine();
            var progress = countdown.Progress;
            ImGui.ProgressBar(progress.Fraction, new Vector2(-1, ImGui.GetFrameHeight()), $"{progress.SecondsLeft}s");
        }

        var centers = catalog.For(profile.Key.Region);

        var center = profile.DataCenter;
        if (DrawOptions("Data center", ref center, centers.Select(c => (c.Id, c.Name))))
            profile = profile with { DataCenter = center, World = 0 };
        var world = profile.World;
        var worlds = centers.FirstOrDefault(c => c.Id == center)?.Worlds ?? [];
        if (DrawOptions("World", ref world, worlds.Select(w => (w.Id, w.Name))))
            profile = profile with { World = world };
        if (centers.Length == 0)
            ImGui.TextDisabled("Worlds are unavailable for this client.");

        var slot = DrawCharacterIndex(profile.CharacterSlot);
        if (slot != profile.CharacterSlot)
            profile = profile with { CharacterSlot = slot };

        if (ImGui.Button(countdown.ButtonLabel, new Vector2(-1, 0)))
        {
            if (countdown.IsRunning)
            {
                countdown.Pause();
                message = "";
            }
            else
                countdown.Start();
        }

        if (profile != original)
            Save(profile);
    }

    private void Save(Profile profile)
    {
        try
        {
            store.Save(profile);
            draft = profile;
            message = "";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            message = "Could not save account settings.";
        }
    }

    public bool TakeStartRequest(GameScreen? screen)
    {
        if (!loaded && (IsOpen || screen is GameScreen.MainMenuScreen or GameScreen.CharacterScreen or GameScreen.Movie))
            Reload();

        return countdown.TryTakeRequest();
    }

    public bool IsRunning => countdown.IsRunning;
    public Profile? CurrentProfile => draft;

    private static bool DrawOptions(string label, ref uint current, IEnumerable<(uint Id, string Name)> values)
    {
        var options = values.ToArray();
        var currentId = current;
        var selected = options.FirstOrDefault(option => option.Id == currentId);
        var changed = false;
        BeginField(label);
        if (ImGui.BeginCombo($"##{label}", selected.Name ?? (current == 0 ? "-" : $"Saved #{current}")))
        {
            if (ImGui.Selectable("-", current == 0) && current != 0)
            {
                current = 0;
                changed = true;
            }
            foreach (var option in options)
            {
                ImGui.PushID((int)option.Id);
                if (ImGui.Selectable(option.Name, option.Id == current) && option.Id != current)
                {
                    current = option.Id;
                    changed = true;
                }
                ImGui.PopID();
            }
            ImGui.EndCombo();
        }
        return changed;
    }

    private static int DrawCharacterIndex(int index)
    {
        BeginField("Character index");
        var buttonSize = new Vector2(ImGui.GetFrameHeight());
        var spacing = ImGui.GetStyle().ItemSpacing.X;
        var fieldWidth = ImGui.GetContentRegionAvail().X - 2 * (buttonSize.X + spacing);
        ImGui.SetNextItemWidth(Math.Max(1, fieldWidth));
        var value = index.ToString(System.Globalization.CultureInfo.InvariantCulture);
        ImGui.InputText("##CharacterIndex", ref value, 2, ImGuiInputTextFlags.ReadOnly);

        ImGui.SameLine();
        ImGui.BeginDisabled(index == Profile.FirstCharacterSlot);
        var decrease = ImGui.Button("-##DecreaseCharacterIndex", buttonSize);
        ImGui.EndDisabled();
        ImGui.SameLine();
        ImGui.BeginDisabled(index == Profile.LastCharacterSlot);
        var increase = ImGui.Button("+##IncreaseCharacterIndex", buttonSize);
        ImGui.EndDisabled();

        return index + (increase ? 1 : 0) - (decrease ? 1 : 0);
    }

    private static void BeginField(string label)
    {
        var column = ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X * 0.45f;
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted(label);
        ImGui.SameLine(column);
        ImGui.SetNextItemWidth(-1);
    }
}
