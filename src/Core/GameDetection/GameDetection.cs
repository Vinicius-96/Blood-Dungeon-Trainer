using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Trainer.Core.GameDetection;

/// <param name="StartedAt">When the process started, in UTC ticks; 0 if unknown. With the id, tells one run of the game from another.</param>
public sealed record DetectedGame(int ProcessId, string PackageFamilyName, Version PackageVersion, string ExecutableName, long StartedAt = 0);

public interface IGameDetector
{
    DetectedGame? Find();
}

/// <summary>
/// Finds a Microsoft Store game by its package identity, which Windows guarantees,
/// instead of trusting a process name.
/// </summary>
/// <param name="executable">
/// The game among the processes of its package, which may also have a launcher and a crash handler, in any order.
/// </param>
public sealed partial class PackagedGameDetector(string packageFamilyName, string? executable = null) : IGameDetector
{
    public DetectedGame? Find()
    {
        var processes = Process.GetProcesses();
        try
        {
            // Every process is asked every time (about half a millisecond): Windows reuses ids, so a
            // remembered refusal could hide the game.
            var found = new List<DetectedGame>();
            foreach (var process in processes)
            {
                if (process.Id <= 4 || GetPackageFullName(process.Id) is not { } fullName) continue;
                if (Parse(fullName) is { } id && id.Family.Equals(packageFamilyName, StringComparison.OrdinalIgnoreCase))
                    found.Add(new DetectedGame(process.Id, id.Family, id.Version, process.ProcessName + ".exe", StartedAt(process)));
            }
            return Choose(found, executable);
        }
        finally
        {
            foreach (var process in processes) process.Dispose();
        }
    }

    /// <summary>The process with the name of the game; without one, the first, so that a renamed game is still reported.</summary>
    public static DetectedGame? Choose(IReadOnlyList<DetectedGame> found, string? executable) =>
        found.FirstOrDefault(game => string.Equals(game.ExecutableName, executable, StringComparison.OrdinalIgnoreCase)) ?? found.FirstOrDefault();

    /// <summary>Name_Version_Arch_Resource_Publisher → family name and version.</summary>
    public static (string Family, Version Version)? Parse(string fullName)
    {
        var parts = fullName.Split('_');
        return parts.Length == 5 && Version.TryParse(parts[1], out var version)
            ? ($"{parts[0]}_{parts[4]}", version)
            : null;
    }

    /// <summary>When a process started, in UTC ticks; 0 if it is gone or unknown.</summary>
    public static long StartedAt(int processId)
    {
        try
        {
            using var process = Process.GetProcessById(processId);
            return StartedAt(process);
        }
        catch (ArgumentException) { return 0; }
    }

    private static long StartedAt(Process process)
    {
        try { return process.StartTime.ToUniversalTime().Ticks; }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { return 0; }
    }

    private static string? GetPackageFullName(int pid)
    {
        const uint queryLimited = 0x1000;
        var handle = OpenProcess(queryLimited, false, pid);
        if (handle == 0) return null;
        try
        {
            uint length = 0;
            if (GetPackageFullName(handle, ref length, null) != 122 || length == 0) return null;
            var buffer = new char[length];
            return GetPackageFullName(handle, ref length, buffer) == 0 ? new string(buffer, 0, (int)length - 1) : null;
        }
        finally { CloseHandle(handle); }
    }

    [DllImport("kernel32.dll")]
    private static extern nint OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, int pid);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(nint handle);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetPackageFullName(nint process, ref uint length, [Out] char[]? name);
}
