using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Lumina.Text.ReadOnly;

namespace CharacterAutoCreate;

internal static unsafe class NativeCreationUi
{
    internal static AtkUnitBase* Find(IGameGui gui, string name)
    {
        var addon = (AtkUnitBase*)gui.GetAddonByName(name, 1).Address;
        return addon != null && addon->IsReady && addon->IsVisible ? addon : null;
    }

    internal static bool Visible(AtkResNode* node)
    {
        for (var i = 0; i < 64 && node != null; i++, node = node->ParentNode)
        {
            if ((node->NodeFlags & NodeFlags.Visible) == 0) return false;
            if (node->ParentNode == null) return true;
        }
        return false;
    }

    internal static AtkComponentBase* Component(AtkResNode* node)
    {
        if (node == null || (int)node->Type < 1000) return null;
        var owner = (AtkComponentNode*)node;
        var component = owner->Component;
        return component != null && component->OwnerNode == owner && component->UldManager.Objects != null &&
            component->UldManager.BaseType == AtkUldManagerBaseType.Component ? component : null;
    }

    internal static AtkResNode* Resolve(AtkUnitBase* addon, params uint[] path)
    {
        if (addon == null || path.Length == 0) return null;
        var scope = &addon->UldManager;
        for (var depth = 0; depth < path.Length; depth++)
        {
            if (scope->NodeList == null || scope->NodeListCount > 4096) return null;
            AtkResNode* match = null;
            for (var i = 0; i < scope->NodeListCount; i++)
            {
                var node = scope->NodeList[i];
                if (node == null || node->NodeId != path[depth]) continue;
                if (match != null) return null;
                match = node;
            }
            if (!Visible(match)) return null;
            if (depth == path.Length - 1) return match;
            var component = Component(match);
            if (component == null) return null;
            scope = &component->UldManager;
        }
        return null;
    }

    internal static string? Text(AtkTextNode* node)
    {
        if (node == null || node->Type != NodeType.Text) return null;
        ref var text = ref node->NodeText;
        if (text.BufUsed < 1 || text.BufUsed > text.BufSize || text.BufUsed > 65536 || text.StringPtr.Value == null)
            return null;
        return new ReadOnlySeStringSpan(text.AsSpan()).ExtractText();
    }

    internal static string? ReadText(AtkUnitBase* addon, params uint[] path)
    {
        var node = Resolve(addon, path);
        if (node == null) return null;
        if (node->Type == NodeType.Text) return Text((AtkTextNode*)node);
        var component = Component(node);
        return component != null && component->GetComponentType() is ComponentType.Button or ComponentType.CheckBox or ComponentType.RadioButton
            ? Text(((AtkComponentButton*)component)->ButtonTextNode) : null;
    }

    internal static AtkEvent* Registered(AtkResNode* node, AtkEventType type, AtkEventListener* listener = null)
    {
        if (node == null) return null;
        AtkEvent* match = null;
        var evt = node->AtkEventManager.Event;
        for (var i = 0; i < 128 && evt != null; i++, evt = evt->NextEvent)
        {
            if (evt->State.EventType != type || (listener != null && evt->Listener != listener)) continue;
            if (match != null || evt->Listener == null || evt->Target != (AtkEventTarget*)node ||
                (evt->State.StateFlags & AtkEventStateFlags.IsGlobalEvent) != 0) return null;
            match = evt;
        }
        return evt == null ? match : null;
    }

    internal static bool Click(AtkUnitBase* addon, params uint[] path)
    {
        var node = Resolve(addon, path);
        var component = Component(node);
        if (component == null || component->GetComponentType() is not (ComponentType.Button or ComponentType.RadioButton or ComponentType.CheckBox) ||
            !((AtkComponentButton*)component)->IsEnabled || (node->NodeFlags & NodeFlags.Enabled) == 0) return false;
        var responseDialog = addon->NameString is "Dialogue" or "CharaMakeSelectYesNo" or "CharaMakeDataImportDialog";
        if (Registered(node, AtkEventType.ButtonClick, responseDialog ? (AtkEventListener*)addon : null) == null) return false;
        // Use the event currently registered on the control. Some event parameters change with each session.
        AtkEventDispatcher.Event click = default;
        click.State.EventType = AtkEventType.ButtonClick;
        // Some listeners close their window and return false. The caller checks the next screen.
        node->DispatchEvent(&click);
        return true;
    }

    internal static bool HasConfirmationCheckbox(AtkUnitBase* yesno)
    {
        var checkbox = ((AddonSelectYesno*)yesno)->ConfirmCheckBox;
        return checkbox != null && checkbox->OwnerNode != null && Visible(&checkbox->OwnerNode->AtkResNode);
    }

    internal static bool RespondYesno(AtkUnitBase* addon, int answer)
    {
        if (addon == null || addon->NameString != "SelectYesno" || answer is not (0 or 1 or 6)) return false;
        var dialog = (AddonSelectYesno*)addon;
        var button = answer == 1 ? dialog->NoButton : dialog->YesButton;
        if (button == null || !button->IsEnabled || button->OwnerNode == null ||
            Resolve(addon, answer == 1 ? 11u : 8u) != &button->OwnerNode->AtkResNode) return false;
        return Callback(addon, true, answer);
    }

    internal static bool Callback(AtkUnitBase* addon, bool close, params int[] values)
    {
        if (addon == null || values.Length > 16) return false;
        AtkValue* args = stackalloc AtkValue[values.Length];
        for (var i = 0; i < values.Length; i++)
        {
            args[i] = default;
            args[i].SetInt(values[i]);
        }
        addon->FireCallback((uint)values.Length, values.Length == 0 ? null : args, close);
        return true;
    }
}
