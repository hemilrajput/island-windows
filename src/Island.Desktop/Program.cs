using System.Globalization;
using System.Runtime.CompilerServices;
using Island.Windows.Windowing;

namespace Island.Desktop;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        if (args is [TaskbarCover.GuardArgument, { } process, { } ready] && int.TryParse(process, NumberStyles.None, CultureInfo.InvariantCulture, out int id))
        {
            TaskbarVeil.Guard(id, ready);
            return;
        }

        Run();
    }

    /// <summary>On its own, so the guard never loads any of it and stays small.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Run() => App.Main();
}
