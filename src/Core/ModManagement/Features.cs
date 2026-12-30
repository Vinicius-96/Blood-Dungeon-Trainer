using Trainer.Core.Hotkeys;
using Trainer.Core.ProcessManagement;

namespace Trainer.Core.ModManagement;

public enum FeatureType { Toggle, Multiplier }

public sealed record FeatureMetadata(
    string Id, string NameKey, string DescriptionKey, string Category, HotkeyGesture Hotkey,
    FeatureType Type, IReadOnlyList<double> Values)
{
    /// <summary>The value that leaves the game unchanged.</summary>
    public double DefaultValue => Values.Count > 0 ? Values[0] : 1;
    public double MinimumValue => DefaultValue;
    public double MaximumValue => Values.Count > 0 ? Values[^1] : 1;

    public static FeatureMetadata Toggle(string id, string category, HotkeyGesture hotkey) =>
        new(id, $"Feature.{id}", $"Feature.{id}.Description", category, hotkey, FeatureType.Toggle, []);

    public static FeatureMetadata Multiplier(string id, string category, HotkeyGesture hotkey, params double[] values)
    {
        if (values.Length < 2 || values.Zip(values.Skip(1), (first, second) => first < second).Contains(false))
            throw new ArgumentException("A multiplier needs at least two increasing values", nameof(values));
        return new(id, $"Feature.{id}", $"Feature.{id}.Description", category, hotkey, FeatureType.Multiplier, values);
    }
}

/// <summary>One mod. Called only by <see cref="FeatureManager"/>, never concurrently.</summary>
public abstract class Feature(FeatureMetadata metadata) : IDisposable
{
    public FeatureMetadata Metadata { get; } = metadata;
    public bool IsEnabled { get; internal set; }
    public double Value { get; internal set; } = metadata.DefaultValue;

    /// <summary>Checks that every variable this mod needs exists. Must not write.</summary>
    public abstract bool Validate(IGameMemory memory);

    /// <summary>Applies the mod. Runs on activation and on every tick. True only if the game holds the value.</summary>
    public abstract bool Apply(IGameMemory memory);

    /// <summary>Undoes what can be undone.</summary>
    public virtual void Revert(IGameMemory memory) { }

    /// <summary>
    /// Tries to undo a change a few times: the game may be moving its data at that moment, and
    /// nothing runs afterwards to repair a failed attempt.
    /// </summary>
    protected internal static void Insist(Func<bool> undo)
    {
        for (var attempt = 0; attempt < 5 && !undo(); attempt++) Thread.Sleep(1);
    }

    /// <summary>Forgets anything remembered about a finished session.</summary>
    public virtual void Forget() { }
    public virtual void Dispose() => GC.SuppressFinalize(this);
}

/// <summary>Keeps a variable at a fixed value, restoring the original afterwards.</summary>
public sealed class HoldValueFeature(FeatureMetadata metadata, string path, double value) : Feature(metadata)
{
    private double? _original;
    public override bool Validate(IGameMemory memory) => memory.TryRead(path, out _);

    public override bool Apply(IGameMemory memory)
    {
        if (!memory.TryRead(path, out var current)) return false;
        if (_original is null)
        {
            if (!memory.TryReadSteady(path, out current)) return false;
            _original = current;
        }
        return current == value || (memory.TryHold(path, value, _original.Value) && memory.TryRead(path, out current) && current == value);
    }

    public override void Revert(IGameMemory memory)
    {
        if (_original is { } original) Insist(() => memory.TryRelease(path, original));
        _original = null;
    }

    public override void Forget() => _original = null;
}

/// <summary>
/// Raises a resource to a floor whenever it drops below it. What was granted stays. With
/// <paramref name="mayBeAbsent"/> the mod waits while the object that owns the variable is away.
/// </summary>
public sealed class KeepAtLeastFeature(FeatureMetadata metadata, string path, Func<IGameMemory, double?> floor, bool mayBeAbsent = false) : Feature(metadata)
{
    public override bool Validate(IGameMemory memory) => (mayBeAbsent || memory.TryRead(path, out _)) && floor(memory) is not null;

    public override bool Apply(IGameMemory memory)
    {
        if (floor(memory) is not { } minimum) return false;
        if (!memory.TryRead(path, out var current)) return mayBeAbsent;
        if (current >= minimum) return true;
        return memory.TryWrite(path, minimum) && memory.TryRead(path, out current) && current >= minimum;
    }
}

/// <summary>
/// Multiplies a value that the game itself recalculates. Several mods may share one; when the
/// game writes a new value, that becomes the new base, so upgrades keep counting.
/// </summary>
public sealed class ScaledVariable(string path)
{
    private readonly Dictionary<string, double> _factors = [];
    private double _base;
    private double? _written;
    private double _replaced; // what the game had just before the last write

    public bool Exists(IGameMemory memory) => memory.TryRead(path, out _);

    public bool Apply(IGameMemory memory, string owner, double factor)
    {
        _factors[owner] = factor;
        return Sync(memory);
    }

    public void Remove(IGameMemory memory, string owner)
    {
        if (_factors.Remove(owner)) Feature.Insist(() => Sync(memory));
    }

    public void Forget() { _factors.Clear(); _written = null; }

    private bool Sync(IGameMemory memory)
    {
        if (!memory.TryRead(path, out var current)) return false;
        if (_written is not { } written || !Same(current, written))
        {
            if (!memory.TryReadSteady(path, out current)) return false;
            // The value from before the last write means that the write was lost: still ours, not a new base.
            if (_written is null || !(Same(current, _written.Value) || Same(current, _replaced))) _base = current;
        }
        if (_factors.Count == 0)
        {
            if (!memory.TryRelease(path, _base)) return false;
            _written = null;
            return true;
        }
        var target = _factors.Values.Aggregate(_base, (value, factor) => value * factor);
        if (!Same(current, target))
        {
            if (!memory.TryHold(path, target, _base)) return false;
            // Noted before checking: if the check fails, the value found next time is still ours, not a new base.
            (_replaced, _written) = (current, target);
            return memory.TryReadSteady(path, out current) && Same(current, target);
        }
        _written = target;
        return true;
    }

    internal static bool Same(double a, double b) => Math.Abs(a - b) <= 1e-9 * Math.Max(1, Math.Max(Math.Abs(a), Math.Abs(b)));
}

public sealed class ScaleFeature(FeatureMetadata metadata, ScaledVariable variable, double? fixedFactor = null) : Feature(metadata)
{
    public override bool Validate(IGameMemory memory) => variable.Exists(memory);
    public override bool Apply(IGameMemory memory) => variable.Apply(memory, Metadata.Id, fixedFactor ?? Value);
    public override void Revert(IGameMemory memory) => variable.Remove(memory, Metadata.Id);
    public override void Forget() => variable.Forget();
}
