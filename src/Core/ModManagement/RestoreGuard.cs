using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using Trainer.Core.Configuration;
using Trainer.Core.GameDetection;
using Trainer.Core.Logging;
using Trainer.Core.ProcessManagement;

namespace Trainer.Core.ModManagement;

/// <summary>
/// Undoes the mods at once when the trainer is killed. A killed program cannot run anything, so this
/// runs in a second, windowless copy of the trainer. It only waits for the trainer to end, uses the
/// note of <see cref="RestoreJournal"/> and ends too. It never starts the trainer again.
/// </summary>
public sealed class RestoreGuard(SettingsStore store, string name, IGameMemoryFactory factory, Func<int, long> startedAt, ILog log) : IDisposable
{
    private const string Argument = "--guard";
    private const string Source = "Guard";
    private static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(100);
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(5);
    private IGameMemory? _memory;
    private (int Id, long StartedAt) _game;

    public static string MutexName(string gameId) => $@"Local\Trainer.{gameId}";
    public static string NoteName(string gameId) => Path.Combine("games", gameId + ".restore");

    /// <summary>Starts the copy that watches over this process.</summary>
    public static void Start(ILog log)
    {
        try
        {
            var started = PackagedGameDetector.StartedAt(Environment.ProcessId);
            var arguments = string.Format(CultureInfo.InvariantCulture, "{0} {1} {2}", Argument, Environment.ProcessId, started);
            Process.Start(new ProcessStartInfo(Environment.ProcessPath, arguments) { UseShellExecute = false })?.Dispose();
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException)
        {
            log.Warn(Source, "Not started; after a forced close the mods are undone only when the trainer opens again", e);
        }
    }

    /// <summary>Does the whole work of the watching copy; false if this is not one.</summary>
    public static bool Run(string[] arguments, string gameId, IGameMemoryFactory factory)
    {
        if (arguments is not [Argument, var id, var started]) return false;
        if (!int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var trainerId)
            || !long.TryParse(started, NumberStyles.None, CultureInfo.InvariantCulture, out var trainerStarted)) return true; // not started by a trainer
        var log = new FileLog(Path.Combine(SettingsStore.DefaultRoot, "logs"), gameId);
        using var guard = new RestoreGuard(new SettingsStore(SettingsStore.DefaultRoot, log), NoteName(gameId), factory, PackagedGameDetector.StartedAt, log);
        try
        {
            using var trainer = Process.GetProcessById(trainerId);
            if (PackagedGameDetector.StartedAt(trainer.Id) == trainerStarted)
                while (!trainer.WaitForExit(Pause)) guard.Watch();
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException) { } // it has ended already
        guard.Finish(() => IsRunning(gameId));
        return true;
    }

    /// <summary>
    /// Called again and again while the trainer runs. Stays connected to the game, and reads what is
    /// noted so that the player can still be found if the game is paused.
    /// </summary>
    public void Watch()
    {
        if (_memory is { IsAlive: false }) Close();
        var note = store.Load<RestoreNote>(name);
        if (note.Values is not { Count: > 0 } values) return;
        if (_memory is null || _game != (note.ProcessId, note.StartedAt))
        {
            Close();
            if (note.StartedAt == 0 || startedAt(note.ProcessId) != note.StartedAt) return;
            try { _memory = factory.Open(note.ProcessId); }
            catch (Exception e) when (e is NotSupportedException or UnauthorizedAccessException) { return; }
            _game = (note.ProcessId, note.StartedAt);
        }
        foreach (var path in values.Keys) _memory.TryRead(path, out _);
    }

    /// <summary>The trainer has ended. Without a note it had undone everything itself.</summary>
    /// <param name="trainerIsBack">A new trainer takes over what is left.</param>
    public void Finish(Func<bool> trainerIsBack)
    {
        Watch();
        if (_memory is null || !store.Exists(name) || trainerIsBack()) return;
        var memory = new RestoreJournal(store, name, log).Open(_memory, new DetectedGame(_game.Id, "", new Version(), "", _game.StartedAt));
        for (var waited = Stopwatch.StartNew(); store.Exists(name) && memory.IsAlive && waited.Elapsed < Patience && !trainerIsBack();)
        {
            Thread.Sleep(5);
            memory.Settle();
        }
    }

    public void Dispose() => Close();

    private void Close()
    {
        _memory?.Dispose();
        _memory = null;
    }

    private static bool IsRunning(string gameId)
    {
        if (!Mutex.TryOpenExisting(MutexName(gameId), out var trainer)) return false;
        trainer.Dispose();
        return true;
    }
}
