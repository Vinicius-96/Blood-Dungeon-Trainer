using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Trainer.Core.Configuration;

namespace Trainer.Native.Interop;

/// <summary>
/// The native core travels inside the trainer, but Windows only loads a library from a file. It is
/// written once per version to <c>bin</c> in the folder of the trainer and compared with the original every time.
/// </summary>
public static class NativeLibraryFile
{
    public const string Name = "Trainer.Native.dll";

    /// <summary>Writes the file if it is missing or different, and loads it.</summary>
    public static void Load(string? root = null)
    {
        var original = Read();
        var path = PathOf(original, root ?? SettingsStore.DefaultRoot);
        for (var attempt = 1; ; attempt++)
        {
            Write(path, original);
            // Kept open while loading, so that nothing can change it after the comparison.
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (!Same(file, original))
            {
                if (attempt < 3) continue;
                throw new IOException($"{path} keeps being changed by another program");
            }
            const uint fromItsFolder = 0x100, fromSystem32 = 0x800;
            if (LoadLibraryEx(path, 0, fromItsFolder | fromSystem32) == IntPtr.Zero)
                throw new DllNotFoundException($"Windows did not load {Name}: {new Win32Exception(Marshal.GetLastWin32Error()).Message}");
            return;
        }
    }

    public static byte[] Read()
    {
        using var stream = typeof(NativeLibraryFile).Assembly.GetManifestResourceStream(Name) ?? throw new DllNotFoundException($"{Name} is missing");
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    public static string PathOf(byte[] original, string root)
    {
        using var sha = SHA256.Create();
        return Path.Combine(root, "bin", BitConverter.ToString(sha.ComputeHash(original), 0, 8).Replace("-", "").ToLowerInvariant(), Name);
    }

    private static void Write(string path, byte[] original)
    {
        if (File.Exists(path))
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (Same(file, original)) return;
        }
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        // The trainer and its guard may do this at the same time.
        var temporary = $"{path}.{Guid.NewGuid():N}.tmp";
        File.WriteAllBytes(temporary, original);
        try { File.Move(temporary, path, true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { File.Delete(temporary); } // in use: compared next
    }

    private static bool Same(Stream file, byte[] original)
    {
        if (file.Length != original.Length) return false;
        var found = new byte[original.Length];
        for (var read = 0; read < found.Length;)
        {
            var count = file.Read(found, read, found.Length - read);
            if (count == 0) return false;
            read += count;
        }
        return found.SequenceEqual(original);
    }

    [DllImport("kernel32.dll", EntryPoint = "LoadLibraryExW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr LoadLibraryEx(string path, nint reserved, uint flags);
}
