using System.Runtime.InteropServices;

namespace CharacterAutoLogin.GameData;

internal sealed class MovieEscape
{
    private long? pressedAt;
    private int releaseFrames;

    public bool HandlingEscape => pressedAt.HasValue || releaseFrames > 0;

    public bool TryPress()
    {
        var foreground = GetForegroundWindow();
        if (foreground == 0 ||
            GetWindowThreadProcessId(foreground, out var processId) == 0 ||
            processId != (uint)Environment.ProcessId)
            return false;

        if (!SendEscape(0))
            return false;

        pressedAt = Environment.TickCount64;
        return true;
    }

    public void Update(bool movieVisible)
    {
        if (releaseFrames > 0)
            releaseFrames--;
        if (pressedAt is { } timestamp && (!movieVisible || Environment.TickCount64 - timestamp >= 50))
            Release();
    }

    public void Release()
    {
        if (pressedAt.HasValue && SendEscape(2))
        {
            pressedAt = null;
            // The game and Dalamud can sample key-up on the following frame.
            releaseFrames = 2;
        }
    }

    private static bool SendEscape(uint flags)
    {
        var input = new KeyboardInput { Type = 1, Key = 0x1B, Flags = flags };
        return SendInput(1, ref input, Marshal.SizeOf<KeyboardInput>()) == 1;
    }

    // Win32 INPUT on x64, including the unused tail of its MOUSEINPUT union member.
    [StructLayout(LayoutKind.Explicit, Size = 40)]
    private struct KeyboardInput
    {
        [FieldOffset(0)] public uint Type;
        [FieldOffset(8)] public ushort Key;
        [FieldOffset(12)] public uint Flags;
    }

    [DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint window, out uint processId);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint count, ref KeyboardInput inputs, int size);
}
