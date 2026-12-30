// Small pieces of newer .NET versions that the .NET inside Windows does not have. The compiler finds most of them by name.
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace System.Runtime.CompilerServices
{
    internal static class IsExternalInit;
}

namespace System
{
    internal readonly struct Index(int value, bool fromEnd = false)
    {
        public int GetOffset(int length) => fromEnd ? length - value : value;
        public static implicit operator Index(int value) => new(value);
    }
}

namespace System.Threading
{
    /// <summary>Used by the <c>lock</c> statement.</summary>
    internal sealed class Lock
    {
        private readonly object _gate = new();

        public Scope EnterScope()
        {
            Monitor.Enter(_gate);
            return new Scope(_gate);
        }

        public readonly ref struct Scope(object gate)
        {
            public void Dispose() => Monitor.Exit(gate);
        }
    }
}

namespace Trainer // every other namespace is inside this one
{
    internal static partial class Missing
    {
        public static TValue? GetValueOrDefault<TKey, TValue>(this Dictionary<TKey, TValue> dictionary, TKey key) =>
            dictionary.TryGetValue(key, out var value) ? value : default;

        public static void Deconstruct<TKey, TValue>(this KeyValuePair<TKey, TValue> pair, out TKey key, out TValue value) =>
            (key, value) = (pair.Key, pair.Value);

        public static bool WaitForExit(this Process process, TimeSpan time) => process.WaitForExit((int)time.TotalMilliseconds);

        extension(Environment)
        {
            public static int ProcessId => Own.Id;
            public static string ProcessPath => Own.Path;
        }

        extension(double)
        {
            public static bool IsFinite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
        }

        extension(Math)
        {
            public static double Clamp(double value, double minimum, double maximum) => Math.Max(minimum, Math.Min(maximum, value));
        }

        extension(File)
        {
            /// <summary>Moves a file, replacing the one already there in a single step.</summary>
            public static void Move(string from, string to, bool overwrite)
            {
                const uint replaceExisting = 0x1;
                if (MoveFileEx(from, to, overwrite ? replaceExisting : 0)) return;
                var error = new Win32Exception(Marshal.GetLastWin32Error());
                const int accessDenied = 5;
                throw error.NativeErrorCode == accessDenied ? new UnauthorizedAccessException(error.Message, error) : new IOException(error.Message, error);
            }
        }

        [DllImport("kernel32.dll", EntryPoint = "MoveFileExW", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool MoveFileEx(string from, string to, uint flags);

        private static class Own
        {
            public static readonly int Id;
            public static readonly string Path;

            static Own()
            {
                using var process = Process.GetCurrentProcess();
                (Id, Path) = (process.Id, process.MainModule!.FileName);
            }
        }
    }
}
