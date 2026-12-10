using System.Globalization;
using System.Numerics;
using System.Text;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Components;
using Dalamud.Interface.ImGuiFileDialog;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin.Services;

namespace CharacterAutoCreate.UI;

internal sealed class CreationWindow : Window
{
    private const int MaximumImportBytes = 1024 * 1024;
    private const float WindowHeight = 350;
    private const float ProgressBarWidth = 176;
    private static readonly string[] Columns = ["Name", "World", "Class", "Appearance", "Birthday", "Guardian", "BackupColumn", "Status"];
    private const string WindowId = "###CharacterAutoCreate";
    private static readonly string[] ClassKeys = Enum.GetNames<StartingClass>();
    private static readonly string[] GuardianKeys = Enum.GetNames<GuardianDeity>();
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);
    private static readonly Dictionary<CreationStatus, (string Icon, string Text, Vector4 Color)> StatusLabels = new()
    {
        [CreationStatus.Pending] = (FontAwesomeIcon.Clock.ToIconString(), "Pending", new(.67f, .70f, .74f, 1)),
        [CreationStatus.Creating] = (FontAwesomeIcon.Spinner.ToIconString(), "Creating", new(.53f, .78f, .97f, 1)),
        [CreationStatus.Completed] = (FontAwesomeIcon.CheckCircle.ToIconString(), "Completed", new(.58f, .85f, .63f, 1)),
        [CreationStatus.NeedsAttention] = (FontAwesomeIcon.ExclamationCircle.ToIconString(), "NeedsAttention", new(.98f, .72f, .43f, 1)),
    };

    private readonly List<CharacterEntry> entries;
    private readonly Action<string> importText;
    private readonly Action<IReadOnlySet<int>> removeRows;
    private readonly ITextureProvider textures;
    private readonly QueueRun queueRun;
    private readonly ManualEntryDialog manual;
    private readonly BackupNamesDialog backups;
    private PluginText text;
    private string fileTooltip = "";
    private string pasteTooltip = "";
    private readonly FileDialogManager files = new();
    private readonly Action<CharacterEntry, int> drawRow;
    private readonly float[] columnWidths = new float[Columns.Length];
    private readonly Dictionary<string, string> nameLabels = [];
    private float nameColumnWidth;
    private (ImFontPtr Font, float Height, float InnerSpacing, float ItemSpacing) measuredFor;
    private float totalColumnWidth;
    private readonly HashSet<int> selectedRows = [];
    private int selectionAnchor = -1;
    private int completed;
    private int total = -1;
    private int progressRevision;
    private string progressLabel = "";
    private QueueMessageException? lastError;
    private string? error;

    public CreationWindow(List<CharacterEntry> entries, Action<string> importText, Action<IReadOnlySet<int>> removeRows,
        ITextureProvider textures, QueueRun queueRun, PluginText text, ManualEntryDialog manual,
        BackupNamesDialog backups)
        : base(text["Title"] + WindowId, ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoSavedSettings)
    {
        this.entries = entries;
        this.importText = importText;
        this.removeRows = removeRows;
        this.textures = textures;
        this.queueRun = queueRun;
        this.manual = manual;
        this.backups = backups;
        this.text = text;
        SetLanguage(text);
        drawRow = DrawRow;
        SizeCondition = ImGuiCond.Always;
    }

    internal void SetLanguage(PluginText language)
    {
        text = language;
        WindowName = text["Title"] + WindowId;
        var fields = string.Join(", ", Columns.Take(6).Select(key => text[key]));
        var hint = text["ImportHint"] + "\n" + fields;
        fileTooltip = text["FileTooltip"] + "\n\n" + hint;
        pasteTooltip = text["PasteTooltip"] + "\n\n" + hint;
        measuredFor = default;
        if (total >= 0) progressLabel = text.Format("Progress", completed, total);
        error = lastError?.Translate(text);
    }

    private void SetError(QueueMessageException? message)
    {
        lastError = message;
        error = message?.Translate(text);
    }

    public override void PreDraw()
    {
        UpdateLayout();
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

    private void UpdateLayout()
    {
        var style = ImGui.GetStyle();
        var lineHeight = ImGui.GetTextLineHeight();
        var metrics = (ImGui.GetFont(), lineHeight, style.ItemInnerSpacing.X, style.ItemSpacing.X);
        if (metrics != measuredFor)
        {
            nameLabels.Clear();
            totalColumnWidth = 0;
            for (var i = 0; i < Columns.Length; i++)
            {
                var header = Columns[i];
                var iconSpace = header switch
                {
                    "Class" => lineHeight + style.ItemInnerSpacing.X,
                    _ => 0,
                };
                var contentWidth = header switch
                {
                    "Name" => lineHeight * 12,
                    "World" => lineHeight * 7,
                    "Class" => ClassKeys.Max(key => ImGui.CalcTextSize(text[key]).X),
                    "Appearance" => ImGui.CalcTextSize("8888888888").X,
                    "Birthday" => ImGui.CalcTextSize("12/32").X,
                    "Guardian" => GuardianKeys.Max(key => ImGui.CalcTextSize(text[key]).X),
                    "BackupColumn" => lineHeight,
                    "Status" => MeasureStatusWidth(style.ItemSpacing.X),
                    _ => 0,
                };
                columnWidths[i] = MathF.Ceiling(Math.Max(ImGui.CalcTextSize(text[header]).X, contentWidth + iconSpace));
                totalColumnWidth += columnWidths[i];
            }
            measuredFor = metrics;
        }

        // The outer window and bordered child each have two padded edges. Reserve the
        // table scrollbar even for an empty queue so adding rows never changes its width.
        var width = totalColumnWidth + 2 * Columns.Length * style.CellPadding.X + Columns.Length + 1
            + 4 * style.WindowPadding.X + 2 * style.ChildBorderSize + style.ScrollbarSize;
        Size = new Vector2(MathF.Ceiling(width / ImGuiHelpers.GlobalScale), WindowHeight);
    }

    public override void Draw()
    {
        if (ImGui.BeginChild("##QueueFrame", Vector2.Zero, true))
        {
            DrawToolbar();
            manual.Draw(text);
            backups.Draw(text);
            if (queueRun.PauseReason is { } reason)
                ImGui.TextWrapped(text[reason] + " (" + text[queueRun.ProgressKey] + ")");
            if (error is not null)
            {
                ImGui.PushStyleColor(ImGuiCol.Text, new Vector4(.98f, .62f, .55f, 1));
                ImGui.PushTextWrapPos(0);
                ImGui.TextUnformatted(error);
                ImGui.PopTextWrapPos();
                ImGui.PopStyleColor();
            }

            DrawTable();
        }
        ImGui.EndChild();
    }

    public override void PostDraw()
    {
        ImGui.PopStyleVar(3);
        ImGui.PopStyleColor(6);
        files.Draw();
    }

    public override void OnClose() => files.Reset();

    private void DrawToolbar()
    {
        var buttonSize = new Vector2(ImGui.GetFrameHeight());
        if (ToolbarButton("##ImportFile", FontAwesomeIcon.FolderOpen, buttonSize))
            files.OpenFileDialog(text["FileTitle"], text["FileFilter"] + "{.csv,.txt}", ImportFile);
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(fileTooltip);
        ImGui.SameLine();
        if (ToolbarButton("##PasteClipboard", FontAwesomeIcon.Paste, buttonSize))
            Import(() => ImGui.GetClipboardText() ?? "");
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(pasteTooltip);
        ImGui.SameLine();
        if (ToolbarButton("##ManualEntry", FontAwesomeIcon.Plus, buttonSize))
        {
            SetError(null);
            manual.Open();
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(text["ManualTooltip"]);
        ImGui.SameLine();
        if (ToolbarButton("##BackupNames", FontAwesomeIcon.AddressBook, buttonSize))
            backups.Open();
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(text["BackupNames"]);
        ImGui.SameLine();
        DrawDeleteMenu(buttonSize);

        var progressWidth = MathF.Round(ProgressBarWidth * ImGuiHelpers.GlobalScale);
        ImGui.SameLine();
        var rightGroupWidth = progressWidth + ImGui.GetStyle().ItemSpacing.X + buttonSize.X;
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + Math.Max(0, ImGui.GetContentRegionAvail().X - rightGroupWidth));
        DrawProgress(progressWidth);
        ImGui.SameLine();
        var running = queueRun.ActiveEntry is not null;
        ImGui.BeginDisabled(!running && !queueRun.CanStart);
        if (ToolbarButton("##RunQueue", running ? FontAwesomeIcon.Pause : FontAwesomeIcon.Play, buttonSize))
        {
            if (running)
                queueRun.Pause();
            else
            {
                try
                {
                    queueRun.Start();
                    SetError(null);
                }
                catch (QueueMessageException ex)
                {
                    SetError(ex);
                }
            }
        }
        ImGui.EndDisabled();
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            ImGui.SetTooltip(text[running ? "Pause" : "Start"]);
    }

    private void DrawDeleteMenu(Vector2 buttonSize)
    {
        const string menuId = "##QueueDeleteMenu";
        const string confirmId = "###QueueClearDialog";
        if (ToolbarButton("##RemoveSelected", FontAwesomeIcon.Trash, buttonSize))
            ImGui.OpenPopup(menuId);
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(text["QueueDeleteMenu"] + "\n" + text["QueueSelectionHint"]);

        var requestClear = false;
        if (ImGui.BeginPopup(menuId))
        {
            if (ImGui.MenuItem(text["QueueSelectAll"], false, selectedRows.Count < entries.Count))
                SelectAllRows();
            if (ImGui.MenuItem(text["QueueDeselect"], false, selectedRows.Count > 0))
                ClearSelection();
            ImGui.Separator();
            if (ImGui.MenuItem(text.Format("QueueDeleteSelected", selectedRows.Count), false, selectedRows.Count > 0))
                DeleteRows(selectedRows);
            requestClear = ImGui.MenuItem(text["QueueClear"] + "...", false, entries.Count > 0);
            ImGui.EndPopup();
        }
        if (requestClear)
        {
            SetError(null);
            ImGui.OpenPopup(confirmId);
        }
        if (!ImGui.IsPopupOpen(confirmId))
            return;
        var clear = text["QueueClear"];
        if (!ImGui.BeginPopupModal(clear + confirmId, ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoSavedSettings))
            return;
        ImGui.TextUnformatted(text.Format("QueueClearConfirm", entries.Count));
        if (ImGui.Button(text["BackupCancel"] + "###CancelClear"))
            ImGui.CloseCurrentPopup();
        ImGui.SameLine();
        if (ImGui.Button(clear + "###ConfirmClear"))
        {
            DeleteRows(Enumerable.Range(0, entries.Count).ToHashSet());
            ImGui.CloseCurrentPopup();
        }
        ImGui.EndPopup();
    }

    private void SelectAllRows()
    {
        selectedRows.UnionWith(Enumerable.Range(0, entries.Count));
        if (selectionAnchor < 0 && entries.Count > 0)
            selectionAnchor = 0;
    }

    private void ClearSelection()
    {
        selectedRows.Clear();
        selectionAnchor = -1;
    }

    private void SelectRow(int index, bool control, bool shift)
    {
        if ((uint)index >= (uint)entries.Count)
            return;
        if (!control)
            selectedRows.Clear();
        if (shift && (uint)selectionAnchor < (uint)entries.Count)
        {
            var first = Math.Min(selectionAnchor, index);
            var last = Math.Max(selectionAnchor, index);
            for (var i = first; i <= last; i++)
                selectedRows.Add(i);
            return;
        }
        selectionAnchor = index;
        if (!selectedRows.Add(index))
            selectedRows.Remove(index);
    }

    private void DeleteRows(IReadOnlySet<int> rows)
    {
        removeRows(rows);
        ClearSelection();
        nameLabels.Clear();
        SetError(null);
    }

    internal static bool ToolbarButton(string id, FontAwesomeIcon icon, Vector2 size)
    {
        var font = UiBuilder.IconFont;
        var code = (int)icon;
        var index = code < font.IndexLookup.Size ? font.IndexLookup[code] : ushort.MaxValue;
        if (index >= font.Glyphs.Size)
            return ImGuiComponents.IconButton(id, icon, size / ImGuiHelpers.GlobalScale);

        var clicked = ImGui.Button(id, size);
        var glyph = font.Glyphs[index];
        // Use the visible outline so a narrow play triangle and a wide folder share a height.
        var scale = MathF.Min(.6f * size.Y / (glyph.Y1 - glyph.Y0), (size.X - 2) / (glyph.X1 - glyph.X0));
        var center = (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) * .5f;
        var origin = center - new Vector2(glyph.X0 + glyph.X1, glyph.Y0 + glyph.Y1) * (.5f * scale);
        ImGui.GetWindowDrawList().AddText(font, font.FontSize * scale, Vector2.Round(origin),
            ImGui.GetColorU32(ImGuiCol.Text), icon.ToIconString(), 0);
        return clicked;
    }

    private void ImportFile(bool accepted, string path)
    {
        if (!accepted)
            return;

        Import(() =>
        {
            using var stream = File.OpenRead(path);
            if (stream.Length > MaximumImportBytes)
                throw new QueueMessageException("FileTooLarge");
            using var reader = new StreamReader(stream, StrictUtf8, detectEncodingFromByteOrderMarks: true);
            return reader.ReadToEnd();
        });
    }

    private void Import(Func<string> read)
    {
        try
        {
            var text = read();
            if (text.Length > MaximumImportBytes || Encoding.UTF8.GetByteCount(text) > MaximumImportBytes)
                throw new QueueMessageException("TextTooLarge");
            importText(text);
            SetError(null);
        }
        catch (DecoderFallbackException)
        {
            SetError(new QueueMessageException("InvalidUtf8"));
        }
        catch (QueueMessageException ex)
        {
            SetError(ex);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            SetError(new QueueMessageException("ImportFailed", ex.Message));
        }
    }

    private void DrawProgress(float width)
    {
        var revision = queueRun.ProgressRevision;
        if (entries.Count != total || progressRevision != revision)
        {
            var done = 0;
            foreach (var entry in entries)
                if (entry.Status == CreationStatus.Completed)
                    done++;
            if (done != completed || total != entries.Count)
                progressLabel = text.Format("Progress", done, entries.Count);
            completed = done;
            total = entries.Count;
            progressRevision = revision;
        }

        ImGui.ProgressBar(total > 0 ? (float)completed / total : 0, new Vector2(width, ImGui.GetFrameHeight()), "");
        var labelPos = (ImGui.GetItemRectMin() + ImGui.GetItemRectMax() - ImGui.CalcTextSize(progressLabel)) * .5f;
        ImGui.GetWindowDrawList().AddText(Vector2.Round(labelPos), ImGui.GetColorU32(ImGuiCol.Text), progressLabel);
    }

    private void DrawTable()
    {
        const ImGuiTableFlags flags = ImGuiTableFlags.ScrollY | ImGuiTableFlags.RowBg |
            ImGuiTableFlags.Borders | ImGuiTableFlags.SizingFixedFit | ImGuiTableFlags.NoSavedSettings |
            ImGuiTableFlags.NoKeepColumnsVisible | ImGuiTableFlags.PadOuterX;
        if (!ImGui.BeginTable("##Queue", Columns.Length, flags))
            return;

        ImGui.TableSetupScrollFreeze(0, 1);
        for (var i = 0; i < Columns.Length; i++)
            ImGui.TableSetupColumn(text[Columns[i]], ImGuiTableColumnFlags.WidthFixed | ImGuiTableColumnFlags.NoResize, columnWidths[i]);
        ImGui.TableNextRow(ImGuiTableRowFlags.Headers);
        foreach (var column in Columns)
            if (ImGui.TableNextColumn())
                DrawCenteredText(text[column]);
        if (entries.Count == 0)
        {
            ImGui.TableNextColumn();
            DrawCenteredText(text["EmptyQueue"], disabled: true);
        }
        else
        {
            ImGuiClip.ClippedDraw(entries, drawRow, ImGui.GetTextLineHeight() + 2 * ImGui.GetStyle().CellPadding.Y);
        }
        ImGui.EndTable();
    }

    private void DrawRow(CharacterEntry entry, int index)
    {
        ImGui.TableNextRow();
        ImGui.TableNextColumn();
        var pos = ImGui.GetCursorPos();
        ImGui.PushID(index);
        var pressed = ImGui.Selectable("##SelectRow", selectedRows.Contains(index),
            ImGuiSelectableFlags.SpanAllColumns | ImGuiSelectableFlags.AllowItemOverlap);
        ImGui.PopID();
        ImGui.SetCursorPos(pos);
        var width = ImGui.GetContentRegionAvail().X;
        if (width != nameColumnWidth)
        {
            nameColumnWidth = width;
            nameLabels.Clear();
        }
        var unnamed = string.IsNullOrWhiteSpace(entry.Name);
        var displayName = entry == queueRun.ActiveEntry ? queueRun.CurrentName : entry.SubmittedName;
        var fullLabel = displayName ?? (unnamed ? text["UseBackupName"] : entry.Name);
        if (!nameLabels.TryGetValue(fullLabel, out var label))
            nameLabels[fullLabel] = label = QueueNameLabel.Fit(fullLabel, width);
        DrawCenteredText(label, disabled: unnamed && displayName == null);
        if (label != fullLabel && ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenOverlapped))
            ImGui.SetTooltip(fullLabel);
        if (ImGui.TableNextColumn())
            DrawCenteredText(entry.World);
        if (ImGui.TableNextColumn())
            DrawClass(entry.Class);
        if (ImGui.TableNextColumn())
            DrawCenteredText(entry.AppearanceSlot.ToString(CultureInfo.InvariantCulture));
        if (ImGui.TableNextColumn())
        {
            if (entry.Birthday is { } birthday)
                DrawCenteredText(birthday.ToString());
            else
                DrawCenteredText(text["NotSet"], disabled: true);
        }
        if (ImGui.TableNextColumn())
        {
            if (entry.Guardian is { } guardian)
                DrawCenteredText(text[Enum.GetName(guardian) ?? "NotSet"]);
            else
                DrawCenteredText(text["NotSet"], disabled: true);
        }
        var overCheckbox = ImGui.TableNextColumn() && DrawBackupChoice(entry, index, unnamed);
        if (pressed && !overCheckbox)
        {
            var io = ImGui.GetIO();
            SelectRow(index, io.KeyCtrl, io.KeyShift);
        }
        if (ImGui.TableNextColumn())
            DrawStatus(entry);
    }

    private float MeasureStatusWidth(float spacing)
    {
        var maxWidth = 0f;
        foreach (var status in StatusLabels.Values)
        {
            var labelWidth = ImGui.CalcTextSize(text[status.Text]).X;
            ImGui.PushFont(UiBuilder.IconFont);
            var iconWidth = ImGui.CalcTextSize(status.Icon).X;
            ImGui.PopFont();
            maxWidth = MathF.Max(maxWidth, iconWidth + spacing + labelWidth);
        }
        return maxWidth;
    }

    private void DrawStatus(CharacterEntry entry)
    {
        var reason = entry.Status switch
        {
            CreationStatus.NameTaken => "NameTaken",
            CreationStatus.WorldUnavailable => "WorldUnavailable",
            CreationStatus.CharacterLimit => "CharacterLimit",
            CreationStatus.DataCenterDailyLimit => "DataCenterDailyLimit",
            CreationStatus.AppearanceUnavailable => "AppearanceUnavailable",
            CreationStatus.NoBackupNames => "NoBackupNames",
            CreationStatus.Unconfirmed => "Unconfirmed",
            _ => null,
        };
        var active = entry == queueRun.ActiveEntry;
        var visibleStatus = entry.Status is CreationStatus.Pending or CreationStatus.Creating
            ? (active ? CreationStatus.Creating : CreationStatus.Pending) : entry.Status;
        var status = StatusLabels.GetValueOrDefault(visibleStatus, StatusLabels[CreationStatus.NeedsAttention]);
        var label = text[status.Text];
        var labelWidth = ImGui.CalcTextSize(label).X;
        ImGui.PushFont(UiBuilder.IconFont);
        CenterContent(labelWidth + ImGui.GetStyle().ItemSpacing.X + ImGui.CalcTextSize(status.Icon).X);
        ImGui.BeginGroup();
        ImGui.TextColored(status.Color, status.Icon);
        ImGui.PopFont();
        ImGui.SameLine();
        ImGui.TextUnformatted(label);
        ImGui.EndGroup();
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenOverlapped) && (active || reason != null))
            ImGui.SetTooltip(active && reason != null ? text[reason] + "\n" + text[queueRun.ProgressKey]
                : text[active ? queueRun.ProgressKey : reason!]);
    }

    private bool DrawBackupChoice(CharacterEntry entry, int index, bool unnamed)
    {
        ImGui.PushID(index);
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(ImGui.GetStyle().FramePadding.X, 0));
        CenterContent(ImGui.GetFrameHeight());
        var enabled = entry.UseBackupName;
        ImGui.BeginDisabled(unnamed);
        if (ImGui.Checkbox("##UseBackup", ref enabled))
        {
            entry.UseBackupName = enabled;
            SetError(null);
        }
        ImGui.EndDisabled();
        var hovered = ImGui.IsMouseHoveringRect(ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            ImGui.SetTooltip(text[unnamed ? "BackupRequired" : "BackupToggle"]);
        ImGui.PopStyleVar();
        ImGui.PopID();
        return hovered;
    }

    private static void CenterContent(float width)
    {
        var offset = MathF.Floor((ImGui.GetContentRegionAvail().X - width) * .5f);
        if (offset > 0)
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + offset);
    }

    private static void DrawCenteredText(string text, bool disabled = false)
    {
        CenterContent(ImGui.CalcTextSize(text).X);
        if (disabled)
            ImGui.TextDisabled(text);
        else
            ImGui.TextUnformatted(text);
    }

    private void DrawClass(StartingClass? startingClass)
    {
        if (startingClass is not { } value)
        {
            DrawCenteredText(text["NotSet"], disabled: true);
            return;
        }

        var size = new Vector2(ImGui.GetTextLineHeight());
        var label = text[Enum.GetName(value) ?? "NotSet"];
        var gap = ImGui.GetStyle().ItemInnerSpacing.X;
        if (textures.TryGetFromGameIcon(62000u + (uint)value, out var texture) && texture.TryGetWrap(out var icon, out _))
            ImGui.Image(icon.Handle, size);
        else
            ImGui.Dummy(size);
        ImGui.SameLine(0, gap);
        ImGui.TextUnformatted(label);
    }
}
