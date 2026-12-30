using System.Diagnostics;

namespace Trainer.Core.ProcessManagement;

/// <summary>Identity of the main module of the running game, read from its PE header.</summary>
public readonly record struct ImageIdentity(uint TimeDateStamp, uint SizeOfImage);

/// <summary>
/// Access to the game's named variables. Paths: <c>global.x</c>, <c>global.struct.x</c>,
/// <c>Object.x</c> (first live instance), <c>~Object.x</c> (or the last one seen, while a paused game
/// keeps it aside; meant for undoing) and <c>@gamespeed</c>.
/// </summary>
public interface IGameMemory : IDisposable
{
    bool IsAlive { get; }
    ImageIdentity Image { get; }

    /// <summary>False when the variable does not exist right now or is not numeric.</summary>
    bool TryRead(string path, out double value);

    /// <summary>
    /// Reads what stays in the game, not what passes through it. A screen that compares upgrades puts
    /// other values there for less than a millisecond in every frame and then brings its own copy back,
    /// which also drops anything written in between. So the same answer has to hold for a few milliseconds.
    /// </summary>
    bool TryReadSteady(string path, out double value);

    /// <summary>Overwrites an existing numeric variable. Never creates variables or changes their type.</summary>
    bool TryWrite(string path, double value);

    /// <summary>Writes a value that has to be undone later. See <see cref="ModManagement.RestoreJournal"/>.</summary>
    /// <param name="spent">The game uses it up little by little, so anything above the original is still ours.</param>
    bool TryHold(string path, double value, double original, bool spent = false);

    /// <summary>
    /// Ends a <see cref="TryHold"/>, writing only if the game does not have the value already. True once it stays there.
    /// </summary>
    bool TryRelease(string path, double original);

    /// <summary>Finishes what could not be undone before, once the game has it within reach. Called on every tick.</summary>
    void Settle();
}

/// <summary>The parts of <see cref="IGameMemory"/> that only depend on reading and writing.</summary>
public abstract class GameMemory : IGameMemory
{
    public abstract bool IsAlive { get; }
    public abstract ImageIdentity Image { get; }
    public abstract bool TryRead(string path, out double value);
    public abstract bool TryWrite(string path, double value);
    public abstract void Dispose();

    public bool TryReadSteady(string path, out double value)
    {
        const double enough = 4, patience = 50; // milliseconds
        var found = TryRead(path, out value);
        double same = 0, last = 0;
        for (var clock = Stopwatch.StartNew(); same < enough && last < patience;)
        {
            Thread.SpinWait(500); // sleeping lasts about a frame, and would meet the same moment of each one
            var foundNow = TryRead(path, out var now);
            var elapsed = clock.Elapsed.TotalMilliseconds;
            // A gap counts little: Windows may have stopped this thread until the next frame.
            same = foundNow == found && now.Equals(value) ? same + Math.Min(elapsed - last, 0.5) : 0;
            (found, value, last) = (foundNow, now, elapsed);
        }
        return found;
    }

    public virtual bool TryHold(string path, double value, double original, bool spent = false) => TryWrite(path, value);

    public virtual bool TryRelease(string path, double original) =>
        (TryReadSteady(path, out var current) && current == original)
        || (TryWrite(path, original) && TryReadSteady(path, out current) && current == original);

    public virtual void Settle() { }
}

public interface IGameMemoryFactory
{
    /// <exception cref="UnauthorizedAccessException">Windows denied access to the process.</exception>
    /// <exception cref="NotSupportedException">The process does not have the expected structures.</exception>
    IGameMemory Open(int processId);
}
