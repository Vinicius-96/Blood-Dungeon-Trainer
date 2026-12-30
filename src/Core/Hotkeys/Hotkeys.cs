using System.Runtime.InteropServices;
using Trainer.Core.Logging;

namespace Trainer.Core.Hotkeys;

[Flags]
public enum HotkeyModifiers : uint { None = 0, Alt = 1, Control = 2, Shift = 4 }

/// <param name="OtherKey">A second key for the same gesture; 0 for none.</param>
public readonly record struct HotkeyGesture(HotkeyModifiers Modifiers, uint VirtualKey, string Label, uint OtherKey = 0)
{
    public static HotkeyGesture Num(int digit) => new(HotkeyModifiers.None, (uint)(0x60 + digit), $"Num {digit}");
    public static HotkeyGesture Ctrl(int digit) => new(HotkeyModifiers.Control, (uint)(0x30 + digit), $"Ctrl {digit}", (uint)(0x60 + digit)); // both rows of numbers
}

public interface IHotkeyRegistrar
{
    bool Register(int id, HotkeyGesture gesture);
    void Unregister(int id);
}

/// <summary>Documented RegisterHotKey API; no keyboard hooks. Must be used from the window's thread.</summary>
public sealed partial class Win32HotkeyRegistrar(nint window) : IHotkeyRegistrar
{
    public const int WmHotkey = 0x0312;
    private const uint NoRepeat = 0x4000;

    public bool Register(int id, HotkeyGesture g) => RegisterHotKey(window, id, (uint)g.Modifiers | NoRepeat, g.VirtualKey);
    public void Unregister(int id) => UnregisterHotKey(window, id);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterHotKey(nint window, int id, uint modifiers, uint key);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterHotKey(nint window, int id);
}

/// <summary>Keeps the hotkeys registered only while they may be used.</summary>
public sealed class HotkeyManager(IHotkeyRegistrar registrar, ILog log) : IDisposable
{
    private readonly Dictionary<int, string> _registered = [];
    private readonly List<(string FeatureId, HotkeyGesture Gesture)> _bindings = [];

    public IReadOnlyCollection<string> Conflicts { get; private set; } = [];

    public void Bind(string featureId, HotkeyGesture gesture)
    {
        if (_bindings.Any(b => b.Gesture.Modifiers == gesture.Modifiers && Keys(b.Gesture).Intersect(Keys(gesture)).Any()))
            throw new InvalidOperationException($"Hotkey {gesture.Label} is already bound");
        _bindings.Add((featureId, gesture));
    }

    public void SetActive(bool active)
    {
        if (active == _registered.Count > 0) return;
        if (!active)
        {
            foreach (var id in _registered.Keys) registrar.Unregister(id);
            _registered.Clear();
            return;
        }
        var conflicts = new List<string>();
        void Register(int id, string feature, HotkeyGesture gesture)
        {
            if (registrar.Register(id, gesture)) _registered[id] = feature;
            else conflicts.Add(gesture.Label);
        }
        for (var i = 0; i < _bindings.Count; i++)
        {
            var (feature, gesture) = _bindings[i];
            Register(i + 1, feature, gesture);
            if (gesture.OtherKey != 0) Register(_bindings.Count + i + 1, feature, new(gesture.Modifiers, gesture.OtherKey, gesture.Label + " (Num)"));
        }
        if (conflicts.Count > 0 && !conflicts.SequenceEqual(Conflicts))
            log.Warn("Hotkeys", "In use by another program: " + string.Join(", ", conflicts));
        Conflicts = conflicts;
    }

    private static uint[] Keys(HotkeyGesture gesture) => gesture.OtherKey == 0 ? [gesture.VirtualKey] : [gesture.VirtualKey, gesture.OtherKey];

    public string? Resolve(int id) => _registered.GetValueOrDefault(id);
    public void Dispose() => SetActive(false);
}
