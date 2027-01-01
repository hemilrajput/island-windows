using System.Runtime.InteropServices;

namespace Island.Windows.Shell;

/// <summary>
/// The shortcuts Windows documents for its own panels, pressed for someone who clicked the matching button. There is no
/// other supported way to open them.
/// </summary>
public static unsafe partial class ShellKeys
{
    private const ushort Windows = 0x5B;

    public static void OpenStart() => Press();

    public static void OpenSearch() => Press('S');

    public static void OpenQuickSettings() => Press('A');

    public static void OpenNotifications() => Press('N');

    public static void ShowDesktop() => Press('D');

    private static void Press(ushort key = 0)
    {
        Input* inputs = stackalloc Input[4];
        int count = 0;
        Add(Windows, 1); // An extended key.
        if (key != 0)
        {
            Add(key, 0);
            Add(key, 2);
        }

        Add(Windows, 1 | 2);
        _ = SendInput((uint)count, inputs, sizeof(Input));

        void Add(ushort code, uint flags) => inputs[count++] = new Input { Type = 1, Key = code, Flags = flags };
    }

    [StructLayout(LayoutKind.Explicit, Size = 40)]
    private struct Input
    {
        [FieldOffset(0)] public uint Type;
        [FieldOffset(8)] public ushort Key;
        [FieldOffset(12)] public uint Flags;
    }

    [LibraryImport("user32.dll")]
    private static partial uint SendInput(uint count, Input* inputs, int size);
}
