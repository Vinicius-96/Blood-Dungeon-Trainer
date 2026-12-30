using System.IO;
using System.Runtime.InteropServices;
using Trainer.Core.Logging;
using Trainer.Core.Sounds;

namespace Trainer.UI.Services;

/// <summary>Plays the sounds that travel inside the trainer. A new sound replaces the one still playing.</summary>
/// <remarks>
/// System.Media.SoundPlayer is not used: Windows keeps reading the sound from memory while it plays,
/// and that class lets the .NET memory manager move it meanwhile.
/// </remarks>
public sealed partial class SoundPlayerService(ILog log) : IDisposable
{
    private const uint Async = 0x1, NoDefault = 0x2, Memory = 0x4;

    private readonly Dictionary<SoundCue, byte[]> _sounds = Enum.GetValues(typeof(SoundCue)).Cast<SoundCue>().ToDictionary(cue => cue, Load);

    public static Stream Open(SoundCue cue) => typeof(SoundPlayerService).Assembly.GetManifestResourceStream($"Sounds.{cue}.wav")
        ?? throw new FileNotFoundException($"Sound {cue} is missing");

    /// <summary>The whole file, in memory that never moves.</summary>
    public static byte[] Load(SoundCue cue)
    {
        using var stream = Open(cue);
        var data = new byte[stream.Length];
        using (var copy = new MemoryStream(data)) stream.CopyTo(copy);
        GCHandle.Alloc(data, GCHandleType.Pinned); // for as long as the trainer runs
        return data;
    }

    /// <summary>Returns at once; without a sound device nothing happens.</summary>
    public void Play(SoundCue cue) => Play(cue, Async);

    /// <summary>For the last sound: returns when it ends.</summary>
    public void PlayToEnd(SoundCue cue) => Play(cue, 0);

    private void Play(SoundCue cue, uint wait)
    {
        if (!PlaySound(Marshal.UnsafeAddrOfPinnedArrayElement(_sounds[cue], 0), 0, wait | NoDefault | Memory))
            log.Warn("Sound", $"{cue} was not played");
    }

    /// <summary>Stops what is still playing, so that Windows lets go of the memory.</summary>
    public void Dispose() => PlaySound(0, 0, 0);

    [DllImport("winmm.dll", EntryPoint = "PlaySoundW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PlaySound(nint sound, nint module, uint flags);
}
