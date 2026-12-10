using System.Runtime.InteropServices;

namespace CharacterAutoCreate;

internal sealed class CreationMovieEscape
{
    private long? pressedAt;
    private int releaseFrames;

    public bool HandlingEscape => pressedAt.HasValue || releaseFrames > 0;

    public bool TrySkip()
    {
        var foreground = GetForegroundWindow();
        if (HandlingEscape || foreground == 0 || GetWindowThreadProcessId(foreground, out var processId) == 0 ||
            processId != (uint)Environment.ProcessId || GetAsyncKeyState(0x1B) < 0 || !SendEscape(0))
            return false;

        pressedAt = Environment.TickCount64;
        return true;
    }

    public void Update()
    {
        if (releaseFrames > 0)
            releaseFrames--;
        if (pressedAt is { } start && Environment.TickCount64 - start >= 50)
            Release();
    }

    public void Release()
    {
        if (pressedAt.HasValue && SendEscape(2))
        {
            pressedAt = null;
            releaseFrames = 2;
        }
    }

    private static bool SendEscape(uint flags)
    {
        var input = new KeyboardInput { Type = 1, Key = 0x1B, Flags = flags };
        return SendInput(1, ref input, Marshal.SizeOf<KeyboardInput>()) == 1;
    }

    // x64 INPUT includes the unused tail of the MOUSEINPUT union.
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

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int key);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint count, ref KeyboardInput input, int size);
}
