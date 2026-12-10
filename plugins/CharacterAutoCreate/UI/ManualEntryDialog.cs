using System.Globalization;
using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace CharacterAutoCreate.UI;

internal sealed class ManualEntryDialog(ClientNaming naming, Action<CharacterEntry> add, Func<IReadOnlyList<string>> getWorlds)
{
    private const string PopupId = "###CharacterAutoCreateManual";
    private static readonly string[] Fields = ["Name", "World", "Class", "Appearance", "Birthday", "Guardian"];
    private static readonly StartingClass[] Classes = Enum.GetValues<StartingClass>();
    private static readonly string[] ClassKeys = Enum.GetNames<StartingClass>();
    private static readonly GuardianDeity[] Guardians = Enum.GetValues<GuardianDeity>();
    private static readonly string[] GuardianKeys = Enum.GetNames<GuardianDeity>();
    private static readonly string[] Numbers = Enumerable.Range(1, 32).Select(i => i.ToString(CultureInfo.InvariantCulture)).ToArray();

    private string name = "";
    private string world = "";
    private string worldFilter = "";
    private int classIndex;
    private int guardianIndex;
    private int appearance = 1;
    private int month = 1;
    private int day = 1;
    private (PluginText? Language, ImFontPtr Font, float Size) measuredFor;
    private float labelWidth;
    private float choiceTextWidth;
    private float dateLabelsWidth;
    private bool focusName;
    private bool added;
    private QueueMessageException? error;

    internal void Open()
    {
        added = false;
        error = null;
        focusName = true;
        ImGui.OpenPopup(PopupId);
    }

    internal void Draw(PluginText text)
    {
        if (!ImGui.IsPopupOpen(PopupId))
            return;

        var style = ImGui.GetStyle();
        var metrics = (text, ImGui.GetFont(), ImGui.GetFontSize());
        if (metrics != measuredFor)
        {
            labelWidth = Fields.Max(key => ImGui.CalcTextSize(text[key]).X);
            choiceTextWidth = MathF.Max(ClassKeys.Max(key => ImGui.CalcTextSize(text[key]).X),
                GuardianKeys.Max(key => ImGui.CalcTextSize(text[key]).X));
            foreach (var candidate in getWorlds())
                choiceTextWidth = MathF.Max(choiceTextWidth, ImGui.CalcTextSize(candidate).X);
            dateLabelsWidth = ImGui.CalcTextSize(text["Month"]).X + ImGui.CalcTextSize(text["Day"]).X;
            measuredFor = metrics;
        }

        var padding = 2 * style.FramePadding.X;
        var comboChrome = ImGui.GetFrameHeight() + padding;
        var datePickerWidth = ImGui.CalcTextSize("88").X + comboChrome;
        var dateGroupWidth = dateLabelsWidth + 2 * datePickerWidth + 3 * style.ItemSpacing.X;
        var fieldWidth = MathF.Max(ImGui.CalcTextSize(text["UseBackupName"]).X + padding,
            MathF.Max(choiceTextWidth + comboChrome, dateGroupWidth));
        var actionsWidth = ImGui.CalcTextSize(text["ManualAdd"]).X + ImGui.CalcTextSize(text["ManualDone"]).X
            + 2 * padding + style.ItemSpacing.X;
        var width = MathF.Max(labelWidth + fieldWidth + 4 * style.CellPadding.X, actionsWidth) + 2 * style.WindowPadding.X;
        ImGui.SetNextWindowSize(new Vector2(MathF.Min(width, ImGui.GetMainViewport().WorkSize.X), 0));
        if (!ImGui.BeginPopupModal(text["ManualTitle"] + PopupId, ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoSavedSettings))
            return;

        if (ImGui.BeginTable("##Fields", 2, ImGuiTableFlags.NoSavedSettings | ImGuiTableFlags.SizingStretchProp))
        {
            ImGui.TableSetupColumn("##Labels", ImGuiTableColumnFlags.WidthFixed, labelWidth);
            ImGui.TableSetupColumn("##Inputs", ImGuiTableColumnFlags.WidthStretch);
            Field(text["Name"]);
            if (focusName)
            {
                ImGui.SetKeyboardFocusHere();
                focusName = false;
            }
            ImGui.InputTextWithHint("##Name", text["UseBackupName"], ref name, 256);
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip(naming.Style == CharacterNameStyle.Global
                    ? text["GlobalNameFormat"] + "\n" + text["BackupRequired"] : text["BackupRequired"]);

            Field(text["World"]);
            DrawWorld(text);
            Field(text["Class"]);
            DrawChoice("##Class", ClassKeys, ref classIndex, text);
            Field(text["Appearance"]);
            ImGui.SetNextItemWidth(MathF.Min(ImGui.GetContentRegionAvail().X,
                ImGui.CalcTextSize("888").X + padding + 2 * (ImGui.GetFrameHeight() + style.ItemInnerSpacing.X)));
            ImGui.InputInt("##Appearance", ref appearance);
            Field(text["Birthday"]);
            var dateWidth = (ImGui.GetContentRegionAvail().X - dateLabelsWidth - 3 * style.ItemSpacing.X) * .5f;
            DrawDatePart("##Month", text["Month"], ref month, 12, dateWidth);
            ImGui.SameLine();
            DrawDatePart("##Day", text["Day"], ref day, 32, dateWidth);
            Field(text["Guardian"]);
            DrawChoice("##Guardian", GuardianKeys, ref guardianIndex, text);
            ImGui.EndTable();
        }

        if (error is not null || added)
        {
            var color = error is not null ? new Vector4(.98f, .62f, .55f, 1) : new Vector4(.58f, .85f, .63f, 1);
            ImGui.PushStyleColor(ImGuiCol.Text, color);
            ImGui.PushTextWrapPos(0);
            ImGui.TextUnformatted(error?.Translate(text) ?? text["ManualAdded"]);
            ImGui.PopTextWrapPos();
            ImGui.PopStyleColor();
        }
        ImGui.Spacing();
        ImGui.Separator();
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + MathF.Max(0, ImGui.GetContentRegionAvail().X - actionsWidth));
        ImGui.PushStyleColor(ImGuiCol.Button, Vector4.Zero);
        if (ImGui.Button(text["ManualDone"] + "###Done"))
            ImGui.CloseCurrentPopup();
        ImGui.PopStyleColor();
        ImGui.SameLine();
        var missingFields = string.IsNullOrWhiteSpace(world);
        ImGui.BeginDisabled(missingFields);
        if (ImGui.Button(text["ManualAdd"] + "###Add"))
            Add();
        ImGui.EndDisabled();
        if (missingFields && ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            ImGui.SetTooltip(text["ManualNameWorldRequired"]);
        ImGui.EndPopup();
    }

    private static void Field(string label)
    {
        ImGui.TableNextRow();
        ImGui.TableNextColumn();
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted(label);
        ImGui.TableNextColumn();
        ImGui.SetNextItemWidth(-1);
    }

    private void DrawWorld(PluginText text)
    {
        var width = ImGui.CalcItemWidth();
        ImGui.SetNextWindowSizeConstraints(new Vector2(width, 0), new Vector2(width, ImGui.GetFrameHeight() * 9));
        if (!ImGui.BeginCombo("##WorldPicker", world))
            return;

        if (ImGui.IsWindowAppearing())
        {
            worldFilter = "";
            ImGui.SetKeyboardFocusHere();
        }
        ImGui.SetNextItemWidth(-1);
        var enter = ImGui.InputTextWithHint("##WorldSearch", text["WorldSearch"], ref worldFilter, 256,
            ImGuiInputTextFlags.EnterReturnsTrue);
        var typed = worldFilter.Trim();
        string? exact = null;
        var any = false;
        foreach (var candidate in getWorlds())
        {
            if (!candidate.Contains(typed, StringComparison.OrdinalIgnoreCase))
                continue;
            if (string.Equals(candidate, typed, StringComparison.OrdinalIgnoreCase))
                exact = candidate;
            any = true;
            if (ImGui.Selectable(candidate, string.Equals(world, candidate, StringComparison.OrdinalIgnoreCase)))
                world = candidate;
        }
        if (!any)
            ImGui.TextDisabled(text["NoWorldsFound"]);
        if (typed.Length > 0 && exact is null && ImGui.Selectable(text.Format("UseTypedWorld", typed) + "###UseTypedWorld"))
            world = typed;
        if (enter && typed.Length > 0)
        {
            world = exact ?? typed;
            ImGui.CloseCurrentPopup();
        }
        ImGui.EndCombo();
    }

    private static void DrawChoice(string id, string[] keys, ref int index, PluginText text)
    {
        if (!ImGui.BeginCombo(id, text[keys[index]]))
            return;
        for (var i = 0; i < keys.Length; i++)
        {
            var selected = i == index;
            if (ImGui.Selectable(text[keys[i]] + "###" + keys[i], selected))
                index = i;
            if (selected)
                ImGui.SetItemDefaultFocus();
        }
        ImGui.EndCombo();
    }

    private static void DrawDatePart(string id, string label, ref int value, int maximum, float width)
    {
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted(label);
        ImGui.SameLine();
        ImGui.SetNextItemWidth(width);
        if (!ImGui.BeginCombo(id, Numbers[value - 1]))
            return;
        for (var i = 1; i <= maximum; i++)
        {
            var selected = i == value;
            if (ImGui.Selectable(Numbers[i - 1], selected))
                value = i;
            if (selected)
                ImGui.SetItemDefaultFocus();
        }
        ImGui.EndCombo();
    }

    private void Add()
    {
        try
        {
            add(new CharacterEntry
            {
                Name = name.Trim(),
                World = world.Trim(),
                Class = Classes[classIndex],
                AppearanceSlot = appearance,
                Birthday = new CharacterBirthday(month, day),
                Guardian = Guardians[guardianIndex],
            });
            name = "";
            added = true;
            focusName = true;
            error = null;
        }
        catch (QueueMessageException ex)
        {
            added = false;
            error = ex;
        }
    }
}
