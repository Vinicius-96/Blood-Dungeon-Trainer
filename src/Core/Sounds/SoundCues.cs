using Trainer.Core.ProcessManagement;

namespace Trainer.Core.Sounds;

public enum SoundCue { Connected, Disconnected, ModOn, ModOff, Reset }

/// <summary>
/// Decides which sound tells what just happened. Each event gives one sound: disconnecting or
/// resetting with several mods on does not also play the sound of each mod.
/// </summary>
public sealed class SoundCues : IDisposable
{
    private readonly Lock _gate = new();
    private readonly TrainerSession _session;
    private readonly Action<SoundCue> _play;
    private HashSet<string> _active = [];
    private bool _connected;

    public SoundCues(TrainerSession session, Action<SoundCue> play)
    {
        (_session, _play) = (session, play);
        _session.Changed += OnChanged;
        _session.WasReset += OnReset;
    }

    public void Dispose()
    {
        _session.Changed -= OnChanged;
        _session.WasReset -= OnReset;
    }

    private void OnReset()
    {
        lock (_gate)
        {
            if (!_connected) return;
            _active = [];
        }
        _play(SoundCue.Reset);
    }

    private void OnChanged()
    {
        SoundCue? cue = null;
        lock (_gate)
        {
            // The game is let go before its mods are turned off, so those count as part of the disconnection.
            var connected = _session.State == ConnectionState.Connected && _session.Game is not null;
            HashSet<string> active = [.. _session.Features.Where(f => f.IsEnabled).Select(f => f.Metadata.Id)];
            if (connected != _connected) cue = connected ? SoundCue.Connected : SoundCue.Disconnected;
            else if (connected && !active.IsSubsetOf(_active)) cue = SoundCue.ModOn;
            else if (connected && !_active.IsSubsetOf(active)) cue = SoundCue.ModOff;
            (_connected, _active) = (connected, active);
        }
        if (cue is { } sound) _play(sound);
    }
}
