using Trainer.Core.Logging;
using Trainer.Core.ProcessManagement;

namespace Trainer.Core.ModManagement;

public enum GuardResult { Ready, NoActiveRun, RestrictedMode }

/// <summary>Game-specific rules on when mods may be used.</summary>
public interface ISessionGuard
{
    GuardResult Check(IGameMemory memory);

    /// <summary>Marks the run as modified, before and while any mod is active. False blocks activation.</summary>
    bool MarkModified(IGameMemory memory);
}

/// <summary>Registers, validates, applies and resets mods. Thread-safe; one failing mod does not affect the rest.</summary>
public sealed class FeatureManager : IDisposable
{
    private const int FailuresBeforeDisable = 10;
    private const int ActivationAttempts = 4;
    private const int UnreadyTicksBeforeReset = 5;
    private const string Source = "Features";
    private readonly Lock _gate = new();
    private readonly List<Feature> _features;
    private readonly Dictionary<string, int> _failures = [];
    private readonly ISessionGuard _guard;
    private readonly ILog _log;
    private IGameMemory? _memory;
    private GuardResult _readiness = GuardResult.NoActiveRun;
    private int _unreadyTicks;

    public FeatureManager(IEnumerable<Feature> features, ISessionGuard guard, ILog log)
    {
        _features = [.. features];
        (_guard, _log) = (guard, log);
        if (_features.Select(f => f.Metadata.Id).Distinct().Count() != _features.Count)
            throw new ArgumentException("Feature ids must be unique", nameof(features));
    }

    /// <summary>Raised outside the lock, from any thread.</summary>
    public event Action? Changed;

    /// <summary>Raised by <see cref="ResetAll"/>, before <see cref="Changed"/>.</summary>
    public event Action? WasReset;

    public IReadOnlyList<Feature> Features => _features;
    public int ActiveCount { get { lock (_gate) return _features.Count(f => f.IsEnabled); } }
    public GuardResult Readiness { get { lock (_gate) return _readiness; } }

    public void Attach(IGameMemory memory)
    {
        lock (_gate)
        {
            _memory = memory;
            Reset(revert: false);
            _readiness = _guard.Check(memory);
        }
        Changed?.Invoke();
    }

    public void Detach()
    {
        lock (_gate)
        {
            Reset(revert: _memory?.IsAlive == true);
            _memory = null;
            _readiness = GuardResult.NoActiveRun;
        }
        Changed?.Invoke();
    }

    public bool Toggle(string id)
    {
        bool enabled;
        lock (_gate) enabled = Find(id).IsEnabled;
        return enabled ? Disable(id) : Enable(id);
    }

    public bool Enable(string id)
    {
        bool ok;
        lock (_gate)
        {
            var feature = Find(id);
            if (feature.Metadata.Type == FeatureType.Multiplier && feature.Value == feature.Metadata.DefaultValue)
                feature.Value = feature.Metadata.Values[1];
            ok = Activate(feature);
        }
        Changed?.Invoke();
        return ok;
    }

    public bool Disable(string id)
    {
        lock (_gate) Deactivate(Find(id), revert: true);
        Changed?.Invoke();
        return true;
    }

    /// <summary>Sets a multiplier; the default value turns the mod off, any other turns it on.</summary>
    public bool SetValue(string id, double value)
    {
        var ok = true;
        lock (_gate)
        {
            var feature = Find(id);
            if (!feature.Metadata.Values.Contains(value))
                throw new ArgumentOutOfRangeException(nameof(value), value, $"Not an allowed value of {id}");
            if (value == feature.Metadata.DefaultValue) Deactivate(feature, revert: true);
            else
            {
                feature.Value = value;
                ok = Activate(feature);
            }
        }
        Changed?.Invoke();
        return ok;
    }

    /// <summary>Turns every mod off. Does nothing if none is on.</summary>
    public void ResetAll()
    {
        lock (_gate)
        {
            if (!_features.Any(f => f.IsEnabled)) return;
            Reset(revert: true);
        }
        _log.Info(Source, "All mods reset");
        WasReset?.Invoke();
        Changed?.Invoke();
    }

    /// <summary>Re-applies active mods; called periodically while connected.</summary>
    public void Tick()
    {
        var changed = false;
        lock (_gate)
        {
            if (_memory is null) return;
            _memory.Settle();
            var readiness = _guard.Check(_memory);
            var active = _features.Where(f => f.IsEnabled).ToList();
            var usable = active.Count == 0 || (readiness == GuardResult.Ready && _guard.MarkModified(_memory));
            // The game may be moving its data during one read, so a single failure is not the end of the run.
            _unreadyTicks = usable ? 0 : _unreadyTicks + 1;
            if (!usable && _unreadyTicks < UnreadyTicksBeforeReset) return;
            changed = readiness != _readiness;
            _readiness = readiness;
            if (active.Count == 0) { }
            else if (!usable)
            {
                _unreadyTicks = 0;
                Reset(revert: true);
                _log.Info(Source, $"Mods turned off: {readiness}");
                changed = true;
            }
            else
            {
                foreach (var feature in active)
                {
                    if (TryApply(feature)) { _failures.Remove(feature.Metadata.Id); continue; }
                    var failures = _failures[feature.Metadata.Id] = _failures.GetValueOrDefault(feature.Metadata.Id) + 1;
                    if (failures < FailuresBeforeDisable) continue;
                    _log.Warn(Source, $"{feature.Metadata.Id} stopped responding and was turned off");
                    Deactivate(feature, revert: true);
                    changed = true;
                }
            }
        }
        if (changed) Changed?.Invoke();
    }

    public void Dispose()
    {
        Detach();
        foreach (var feature in _features) feature.Dispose();
    }

    private bool Activate(Feature feature)
    {
        var id = feature.Metadata.Id;
        var problem = Problem(feature);
        // The game may have been recalculating its values at that very moment.
        for (var attempt = 1; attempt < ActivationAttempts && problem is not null && _memory is not null; attempt++)
        {
            Thread.Sleep(2);
            problem = Problem(feature);
        }
        if (problem is null)
        {
            if (!feature.IsEnabled) _log.Info(Source, $"{id} on");
            feature.IsEnabled = true;
            return true;
        }
        _log.Warn(Source, $"{id} not activated: {problem}");
        Deactivate(feature, revert: true);
        return false;
    }

    /// <summary>Tries to apply a mod for the first time; null when the game holds its value.</summary>
    private string? Problem(Feature feature) =>
        _memory is null ? "not connected"
        : (_readiness = _guard.Check(_memory)) != GuardResult.Ready ? _readiness.ToString()
        : !Safe(() => feature.Validate(_memory), feature.Metadata.Id) ? "its variables were not found"
        : !_guard.MarkModified(_memory) ? "the run could not be marked as modified"
        : !TryApply(feature) ? "the game did not keep the value"
        : null;

    private void Deactivate(Feature feature, bool revert)
    {
        if (revert && _memory is { } memory) Safe(() => { feature.Revert(memory); return true; }, feature.Metadata.Id);
        if (!revert) feature.Forget();
        if (feature.IsEnabled) _log.Info(Source, $"{feature.Metadata.Id} off");
        feature.IsEnabled = false;
        feature.Value = feature.Metadata.DefaultValue;
        _failures.Remove(feature.Metadata.Id);
    }

    private void Reset(bool revert)
    {
        foreach (var feature in _features) Deactivate(feature, revert);
    }

    private bool TryApply(Feature feature) => Safe(() => feature.Apply(_memory!), feature.Metadata.Id);

    private bool Safe(Func<bool> action, string id)
    {
        try { return action(); }
        catch (Exception e) { _log.Error(Source, $"{id} failed", e); return false; }
    }

    private Feature Find(string id) => _features.Find(f => f.Metadata.Id == id) ?? throw new KeyNotFoundException(id);
}
