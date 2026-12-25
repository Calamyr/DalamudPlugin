using System.Numerics;
using System.Text;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;

namespace CharacterAutoCreate.UI;

internal sealed class BackupNamesDialog(ClientNaming naming, List<string> names)
{
    private const string PopupId = "###CharacterAutoCreateBackupNames";
    private const int MaximumBytes = 1024 * 1024;
    private byte[] editor = [];
    private int length;
    private List<string> preview = [];
    private readonly HashSet<string> namesAtOpen = new(StringComparer.OrdinalIgnoreCase);
    private QueueMessageException? validationError;
    private QueueMessageException? actionError;
    private bool focusEditor;

    internal void Open()
    {
        namesAtOpen.Clear();
        namesAtOpen.UnionWith(names);
        var draft = string.Join('\n', names);
        var bytes = Encoding.UTF8.GetByteCount(draft);
        // Leave room past the limit so typing at the boundary produces a visible error.
        EnsureCapacity(Math.Max(bytes + 1, MaximumBytes + 5));
        length = Encoding.UTF8.GetBytes(draft, editor);
        editor[length] = 0;
        UpdatePreview();
        focusEditor = true;
        ImGui.OpenPopup(PopupId);
    }

    internal void Draw(PluginText text)
    {
        if (!ImGui.IsPopupOpen(PopupId))
            return;

        var width = MathF.Min(25 * ImGui.GetFontSize(), ImGui.GetMainViewport().WorkSize.X);
        ImGui.SetNextWindowSize(new Vector2(width, 0));
        if (!ImGui.BeginPopupModal(text["BackupNames"] + PopupId, ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoSavedSettings))
            return;

        var frame = ImGui.GetFrameHeight();
        if (ImGui.BeginTable("##BackupTools", 2, ImGuiTableFlags.NoSavedSettings | ImGuiTableFlags.SizingStretchProp))
        {
            ImGui.TableSetupColumn("##Help", ImGuiTableColumnFlags.WidthStretch);
            ImGui.TableSetupColumn("##DraftTools", ImGuiTableColumnFlags.WidthFixed, 2 * frame + ImGui.GetStyle().ItemSpacing.X);
            ImGui.TableNextColumn();
            ImGui.PushTextWrapPos(0);
            ImGui.TextUnformatted(text["BackupSeparators"]);
            if (naming.Style == CharacterNameStyle.Global)
                ImGui.TextUnformatted(text["BackupPairs"]);
            ImGui.PopTextWrapPos();
            ImGui.TableNextColumn();
            if (CreationWindow.ToolbarButton("##AppendClipboard", FontAwesomeIcon.Paste, new Vector2(frame)))
                AppendClipboard(ImGui.GetClipboardTextU8());
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip(text["BackupPaste"]);
            ImGui.SameLine();
            ImGui.BeginDisabled(length == 0);
            if (CreationWindow.ToolbarButton("##ClearDraft", FontAwesomeIcon.Eraser, new Vector2(frame)))
            {
                editor[0] = 0;
                length = 0;
                UpdatePreview();
            }
            ImGui.EndDisabled();
            if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                ImGui.SetTooltip(text["BackupClearDraft"]);
            ImGui.EndTable();
        }

        if (focusEditor)
        {
            ImGui.SetKeyboardFocusHere();
            focusEditor = false;
        }
        var flags = PrepareKeyboardPaste();
        var editorHeight = 4 * ImGui.GetTextLineHeight() + 2 * ImGui.GetStyle().FramePadding.Y;
        if (ImGui.InputTextMultiline("##BackupDraft", editor.AsSpan(), new Vector2(-1, editorHeight), flags))
        {
            length = editor.AsSpan().IndexOf((byte)0);
            UpdatePreview();
        }

        ImGui.TextUnformatted(text["BackupPreview"]);
        if (validationError is null)
        {
            var count = text.Format("BackupCount", preview.Count);
            ImGui.SameLine();
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + Math.Max(0, ImGui.GetContentRegionAvail().X - ImGui.CalcTextSize(count).X));
            ImGui.TextDisabled(count);
        }
        if (ImGui.BeginChild("##BackupPreview", new Vector2(0, 4 * ImGui.GetTextLineHeightWithSpacing() + 2 * ImGui.GetStyle().WindowPadding.Y), true))
        {
            var clip = ImGui.ImGuiListClipper();
            clip.Begin(preview.Count, ImGui.GetTextLineHeightWithSpacing());
            while (clip.Step())
                for (var i = clip.DisplayStart; i < clip.DisplayEnd; i++)
                    ImGui.TextUnformatted($"{i + 1}.  {preview[i]}");
            clip.Destroy();
        }
        ImGui.EndChild();

        if ((actionError ?? validationError) is { } error)
        {
            ImGui.PushStyleColor(ImGuiCol.Text, new Vector4(.98f, .62f, .55f, 1));
            ImGui.PushTextWrapPos(0);
            ImGui.TextUnformatted(error.Translate(text));
            ImGui.PopTextWrapPos();
            ImGui.PopStyleColor();
        }
        ImGui.Separator();
        var cancel = text["BackupCancel"];
        var saveLabel = text["BackupSave"];
        var style = ImGui.GetStyle();
        var buttonsWidth = ImGui.CalcTextSize(cancel).X + ImGui.CalcTextSize(saveLabel).X + 4 * style.FramePadding.X + style.ItemSpacing.X;
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + Math.Max(0, ImGui.GetContentRegionAvail().X - buttonsWidth));
        ImGui.PushStyleColor(ImGuiCol.Button, Vector4.Zero);
        if (ImGui.Button(cancel + "###BackupCancel"))
            ImGui.CloseCurrentPopup();
        ImGui.PopStyleColor();
        ImGui.SameLine();
        ImGui.BeginDisabled(validationError is not null);
        if (ImGui.Button(saveLabel + "###BackupSave"))
        {
            // The queue keeps running while the editor is open. A stale draft
            // must not restore names rejected or registered during this edit.
            namesAtOpen.ExceptWith(names);
            names.Clear();
            names.AddRange(preview.Where(name => !namesAtOpen.Contains(name)));
            ImGui.CloseCurrentPopup();
        }
        ImGui.EndDisabled();
        ImGui.EndPopup();
    }

    private void EnsureCapacity(int required)
    {
        if (editor.Length < required)
            Array.Resize(ref editor, required);
    }

    private ImGuiInputTextFlags PrepareKeyboardPaste()
    {
        var io = ImGui.GetIO();
        if (!(io.KeyCtrl && ImGui.IsKeyPressed(ImGuiKey.V, false)) && !(io.KeyShift && ImGui.IsKeyPressed(ImGuiKey.Insert, false)))
            return ImGuiInputTextFlags.None;

        var bytes = ImGui.GetClipboardTextU8().Length;
        if (bytes > MaximumBytes)
        {
            actionError = new QueueMessageException("TextTooLarge");
            return ImGuiInputTextFlags.ReadOnly;
        }
        // Native paste may replace a selection. Let ImGui apply it in full before validating the result.
        EnsureCapacity(length + bytes + 1);
        return ImGuiInputTextFlags.None;
    }

    private void AppendClipboard(ReadOnlySpan<byte> bytes)
    {
        if (bytes.IsEmpty)
            return;
        var newline = length > 0 && editor[length - 1] != (byte)'\n';
        if (bytes.Length > MaximumBytes - length - (newline ? 1 : 0))
        {
            actionError = new QueueMessageException("TextTooLarge");
            return;
        }
        if (newline)
            editor[length++] = (byte)'\n';
        bytes.CopyTo(editor.AsSpan(length));
        length += bytes.Length;
        editor[length] = 0;
        UpdatePreview();
    }

    private void UpdatePreview()
    {
        actionError = null;
        try
        {
            if (length > MaximumBytes)
                throw new QueueMessageException("TextTooLarge");
            preview = BackupNameInput.Parse(Encoding.UTF8.GetString(editor, 0, length), naming);
            validationError = null;
        }
        catch (QueueMessageException ex)
        {
            preview = [];
            validationError = ex;
        }
    }
}
