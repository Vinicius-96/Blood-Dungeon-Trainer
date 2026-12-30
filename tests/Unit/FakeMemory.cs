using Trainer.Core.Logging;
using Trainer.Core.ProcessManagement;

namespace Trainer.Tests;

public sealed class FakeMemory : GameMemory
{
    public Dictionary<string, double> Values { get; } = [];
    public HashSet<string> ReadOnly { get; } = [];
    public override bool IsAlive => !Ended;
    public bool Ended { get; set; }
    public bool Disposed { get; private set; }
    public override ImageIdentity Image => Build;
    public ImageIdentity Build { get; init; } = new(0x6B1B6E21, 0x1E2C000);

    /// <summary>State of the game in the middle of a normal run.</summary>
    public static FakeMemory InRun() => new()
    {
        Values =
        {
            ["ScoreKeeper.hits"] = 2, ["ScoreKeeper.hitsMax"] = 4, ["ScoreKeeper.godMode"] = 0, ["global.cached_stats.luck"] = 1, ["global.cached_stats.money"] = 1,
            ["global.cached_stats.moveSpeed"] = 1.22, ["Main.metaCurrency"] = 100, ["global.bonesCollectedThisRun"] = 0,
            ["Player.oxygen"] = 300, ["global.oxygenMax"] = 1200, ["global.cheating"] = 0, ["global.daily"] = 0,
            ["global.treasureCollectedThisRun"] = 25, ["global.reRollsLeft"] = 0, ["global.banishesLeft"] = 1,
            ["global.cached_stats.dmg"] = 1.075, ["global.cached_stats.cooldown"] = 1.3, ["global.cached_stats.blood"] = 1.05,
            ["@gamespeed"] = 60, ["global.cached_stats.jumps"] = 0, ["Player.doubleJumpsLeft"] = 0,
        },
    };

    /// <summary>Makes the read that follows the next successful write of this variable fail, as when the game is replacing the object.</summary>
    public string? HideAfterWrite { get; set; }
    private bool _hidden;

    /// <summary>Makes the next read of this variable fail.</summary>
    public string? HideNextRead { get; set; }

    /// <summary>Makes the next reads and writes of this variable fail, as while the game moves its data.</summary>
    public (string Path, int Times) Unreachable { get; set; }

    /// <summary>While the game is paused its player is put aside, and only paths with "~" still reach it.</summary>
    public bool Paused { get; set; }

    /// <summary>
    /// What a screen that compares upgrades does, measured in the game: in every frame it keeps a copy of
    /// the values, puts these ones there for less than a millisecond and then brings the copy back, so
    /// what is read in between is not what stays and what is written in between is lost.
    /// </summary>
    public Dictionary<string, double> Compared { get; } = [];
    private readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();
    private bool IsComparing(string path) => Compared.ContainsKey(path) && _clock.Elapsed.TotalMilliseconds % 16.7 < 0.9;

    /// <summary>False for a trainer that has not seen the player yet: a paused one cannot be found then.</summary>
    public bool PlayerSeen { get; set; } = true;

    private bool IsUnreachable(string path)
    {
        if (Paused && !PlayerSeen && path.StartsWith("~Player.")) return true;
        if (Paused && path.StartsWith("Player.")) return true;
        if (path != Unreachable.Path || Unreachable.Times == 0) return false;
        Unreachable = (path, Unreachable.Times - 1);
        return true;
    }

    public override bool TryRead(string path, out double value)
    {
        if (IsUnreachable(path)) { value = 0; return false; }
        if (path == HideNextRead)
        {
            (HideNextRead, value) = (null, 0);
            return false;
        }
        if (IsComparing(path)) { value = Compared[path]; return true; }
        if (_hidden && path == HideAfterWrite)
        {
            (_hidden, HideAfterWrite, value) = (false, null, 0);
            return false;
        }
        return Values.TryGetValue(path.TrimStart('~'), out value);
    }

    public override bool TryWrite(string path, double value)
    {
        if (IsUnreachable(path)) return false;
        path = path.TrimStart('~');
        if (!Values.ContainsKey(path)) return false;
        if (IsComparing(path)) return true;
        if (!ReadOnly.Contains(path)) Values[path] = value;
        _hidden |= path == HideAfterWrite;
        return true;
    }

    public override void Dispose() => Disposed = true;
}

public sealed class NullLog : ILog { public void Write(LogLevel level, string source, string message, Exception? error = null) { } }

public static class TemporaryFolder
{
    public static DirectoryInfo Create() => Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "trainer-tests-" + Guid.NewGuid().ToString("N")));
}
