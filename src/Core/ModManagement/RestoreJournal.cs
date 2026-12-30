using Trainer.Core.Configuration;
using Trainer.Core.GameDetection;
using Trainer.Core.Logging;
using Trainer.Core.ProcessManagement;

namespace Trainer.Core.ModManagement;

/// <summary>What a variable had before a mod, and what the mod put there.</summary>
/// <param name="Spent">The game uses it up little by little, so anything above the original is still the mod's.</param>
/// <param name="Before">What the mods had there before this; it is still there if the last write was lost.</param>
public readonly record struct HeldValue(double Original, double Written, bool Spent = false, double? Before = null)
{
    public bool IsStillThere(double current) => !ScaledVariable.Same(current, Original)
        && (Spent ? current > Original && current <= Written : ScaledVariable.Same(current, Written) || (Before is { } before && ScaledVariable.Same(current, before)));
}

/// <summary>The temporary values in the game right now, and which run of the game they belong to.</summary>
public sealed class RestoreNote
{
    public int ProcessId { get; set; }
    public long StartedAt { get; set; }
    public Dictionary<string, HeldValue>? Values { get; set; }
}

/// <summary>
/// Keeps the original values on disk while mods change them. If the trainer is killed, the next one
/// puts them back, as long as the same game is still open. What is out of reach at that moment, such as
/// the player of a paused game, stays noted and is put back when it returns.
/// </summary>
public sealed class RestoreJournal(SettingsStore store, string name, ILog log)
{
    private const string Source = "Restore";
    private const int Attempts = 5; // the game may be moving its data during one read

    /// <summary>Undoes what a killed trainer left, then returns the memory that notes each temporary value.</summary>
    public IGameMemory Open(IGameMemory memory, DetectedGame game)
    {
        var note = store.Load<RestoreNote>(name);
        var same = note.Values is { Count: > 0 } && note.ProcessId == game.ProcessId && game.StartedAt != 0 && note.StartedAt == game.StartedAt;
        var noting = new NotingMemory(memory, this, game, same ? note.Values! : []);
        for (var attempt = 0; attempt < Attempts; attempt++) noting.Settle();
        if (same) log.Info(Source, $"The trainer was not closed normally; put back: {(noting.PutBack.Count > 0 ? string.Join(", ", noting.PutBack) : "nothing, the game had already replaced the values")}");
        noting.Save();
        return noting;
    }

    private void Save(DetectedGame game, Dictionary<string, HeldValue> values)
    {
        if (values.Count == 0) store.Delete(name);
        else store.Save(name, new RestoreNote { ProcessId = game.ProcessId, StartedAt = game.StartedAt, Values = values });
    }

    /// <param name="left">What an earlier trainer could not undo.</param>
    private sealed class NotingMemory(IGameMemory game, RestoreJournal journal, DetectedGame identity, Dictionary<string, HeldValue> left) : GameMemory
    {
        private readonly Dictionary<string, HeldValue> _held = new(left);
        private readonly HashSet<string> _owed = [.. left.Keys]; // noted, but no longer wanted by any mod

        /// <summary>What has been undone for an earlier trainer or run.</summary>
        public HashSet<string> PutBack { get; } = [];
        public override bool IsAlive => game.IsAlive;
        public override ImageIdentity Image => game.Image;
        public override bool TryRead(string path, out double value) => game.TryRead(path, out value);
        public override bool TryWrite(string path, double value) => game.TryWrite(path, value);

        public void Save() => journal.Save(identity, _held);

        public override void Settle()
        {
            if (_owed.Count == 0) return;
            foreach (var path in _owed.ToList())
            {
                var reach = path.StartsWith("@", StringComparison.Ordinal) || path.StartsWith("global.", StringComparison.Ordinal) ? path : "~" + path; // even in a paused game
                if (!game.TryRead(reach, out var current)) continue; // away for now
                if (!_held[path].IsStillThere(current) && !game.TryReadSteady(reach, out current)) continue;
                if (_held[path].IsStillThere(current))
                {
                    // Not over yet: the next pass checks it, as the game may have been changing it too.
                    if (game.TryWrite(reach, _held[path].Original)) PutBack.Add(path);
                    continue;
                }
                _owed.Remove(path);
                _held.Remove(path);
                Save();
            }
        }

        /// <summary>A path is noted without the mark that reaches a paused game.</summary>
        private static string Name(string path) => path.TrimStart('~');

        public override bool TryHold(string path, double value, double original, bool spent = false)
        {
            _owed.Remove(Name(path));
            var known = _held.TryGetValue(Name(path), out var before);
            var held = new HeldValue(original, value, spent, !known ? null : ScaledVariable.Same(before.Written, value) ? before.Before : before.Written);
            var changed = (!known || before != held) && double.IsFinite(original) && double.IsFinite(value);
            // Noted first: a trainer killed right after the write must still find it.
            if (changed) { _held[Name(path)] = held; Save(); }
            if (game.TryHold(path, value, original, spent)) return true;
            if (changed)
            {
                if (known) _held[Name(path)] = before; else _held.Remove(Name(path));
                Save();
            }
            return false;
        }

        public override bool TryRelease(string path, double original)
        {
            if (!game.TryRelease(path, original))
            {
                if (_held.ContainsKey(Name(path))) _owed.Add(Name(path)); // stays noted until it can be undone
                return false;
            }
            _owed.Remove(Name(path));
            if (_held.Remove(Name(path))) Save();
            return true;
        }

        public override void Dispose()
        {
            if (!game.IsAlive && _held.Count > 0) { _held.Clear(); Save(); }
            game.Dispose();
        }
    }
}
